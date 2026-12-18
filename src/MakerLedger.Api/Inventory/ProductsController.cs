using MakerLedger.Api.Auth;
using MakerLedger.Api.Shops;
using MakerLedger.Core.Entities;
using MakerLedger.Infrastructure.Inventory;
using MakerLedger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MakerLedger.Api.Live;

namespace MakerLedger.Api.Inventory;

/// <summary>Products of one shop, their recipes, and their stock. Someone else's shop or product answers 404.</summary>
[ApiController]
[Authorize]
[Route("api/shops/{shopId:int}/products")]
[LiveUpdates(LiveArea.Products)]
public sealed class ProductsController(MakerLedgerDbContext db, InventoryService inventory) : ControllerBase
{
    private IQueryable<Product> ProductsWithRecipe(int shopId) =>
        db.Products.Include(p => p.Materials).ThenInclude(pm => pm.Material).Where(p => p.ShopId == shopId);

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductDto>>> GetAll(int shopId, bool includeArchived = false, CancellationToken ct = default)
    {
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();

        var products = await ProductsWithRecipe(shopId).AsNoTracking()
            .Where(p => includeArchived || p.IsActive)
            .OrderBy(p => p.Name)
            .ToListAsync(ct);
        return products.Select(ProductDto.From).ToList();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ProductDto>> GetById(int shopId, int id, CancellationToken ct)
    {
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();

        var product = await ProductsWithRecipe(shopId).AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
        return product is null ? NotFound() : ProductDto.From(product);
    }

    [HttpPost]
    public async Task<ActionResult<ProductDto>> Create(int shopId, CreateProductRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();

        if (request.Kind == ProductKind.Digital
            && (request.StockQuantity is not null || request.LowStockThreshold is not null || request.Materials is { Count: > 0 }))
        {
            return Invalid("Digital products have no stock, low-stock threshold or materials.");
        }

        var sku = Clean(request.Sku);
        if (sku is not null && await db.Products.AnyAsync(p => p.ShopId == shopId && p.Sku == sku, ct))
        {
            return Conflict(new ProblemDetails { Title = $"This shop already has a product with SKU '{sku}'." });
        }

        var product = new Product
        {
            ShopId = shopId,
            Name = request.Name.Trim(),
            Sku = sku,
            EtsyListingId = request.EtsyListingId,
            Kind = request.Kind,
            LowStockThreshold = request.LowStockThreshold,
        };

        var recipeError = await SetRecipeAsync(product, shopId, request.Materials, ct);
        if (recipeError is not null) return Invalid(recipeError);

        db.Products.Add(product);
        await db.SaveChangesAsync(ct);

        // Starting stock goes through a Count, so it appears in the stock history like every other change.
        if (request.StockQuantity is int stock)
        {
            await inventory.AdjustProductAsync(product.Id, StockAdjustmentKind.Count, stock, null, "Starting stock", ct);
        }

        return CreatedAtAction(nameof(GetById), new { shopId, id = product.Id }, ProductDto.From(product));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ProductDto>> Update(int shopId, int id, UpdateProductRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();

        var product = await ProductsWithRecipe(shopId).SingleOrDefaultAsync(p => p.Id == id, ct);
        if (product is null) return NotFound();

        if (product.Kind == ProductKind.Digital && (request.LowStockThreshold is not null || request.Materials is { Count: > 0 }))
        {
            return Invalid("Digital products have no low-stock threshold or materials.");
        }

        var sku = Clean(request.Sku);
        if (sku is not null && await db.Products.AnyAsync(p => p.ShopId == shopId && p.Id != id && p.Sku == sku, ct))
        {
            return Conflict(new ProblemDetails { Title = $"This shop already has a product with SKU '{sku}'." });
        }

        product.Name = request.Name.Trim();
        product.Sku = sku;
        product.EtsyListingId = request.EtsyListingId;
        product.LowStockThreshold = request.LowStockThreshold;
        product.IsActive = request.IsActive;

        var recipeError = await SetRecipeAsync(product, shopId, request.Materials, ct);
        if (recipeError is not null) return Invalid(recipeError);

        await db.SaveChangesAsync(ct);
        return ProductDto.From(product);
    }

    /// <summary>Only products that were never sold can be deleted. Sold ones are archived instead, so old orders keep their product.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int shopId, int id, CancellationToken ct)
    {
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();

        var product = await db.Products.SingleOrDefaultAsync(p => p.ShopId == shopId && p.Id == id, ct);
        if (product is null) return NotFound();

        if (await db.OrderItems.AnyAsync(i => i.ProductId == id, ct))
        {
            return Conflict(new ProblemDetails
            {
                Title = "This product has sales, so it can't be deleted.",
                Detail = "Archive it instead (set isActive to false): it disappears from lists but old orders and reports keep it.",
            });
        }

        // One SaveChanges = one transaction: the product's stock history goes with it.
        db.StockMovements.RemoveRange(await db.StockMovements.Where(m => m.ProductId == id).ToListAsync(ct));
        db.Products.Remove(product);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Restock (add) or Count (set) the product's stock.</summary>
    [HttpPost("{id:int}/stock")]
    public Task<ActionResult<StockChangeResult<ProductDto>>> AdjustStock(int shopId, int id, StockAdjustmentRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Quantity != decimal.Truncate(request.Quantity))
        {
            return Task.FromResult<ActionResult<StockChangeResult<ProductDto>>>(Invalid("Products are counted in whole units."));
        }

        return ChangeStockAsync(shopId, id,
            () => inventory.AdjustProductAsync(id, request.Kind, (int)request.Quantity, request.CountedOn, request.Note, ct), ct);
    }

    /// <summary>"I made N": product stock goes up, the recipe's materials go down.</summary>
    [HttpPost("{id:int}/production")]
    public Task<ActionResult<StockChangeResult<ProductDto>>> RecordProduction(int shopId, int id, ProductionRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeStockAsync(shopId, id, () => inventory.RecordProductionAsync(id, request.Quantity, request.Note, ct), ct);
    }

    private async Task<ActionResult<StockChangeResult<ProductDto>>> ChangeStockAsync(
        int shopId, int id, Func<Task<IReadOnlyList<Core.Inventory.StockAlert>>> change, CancellationToken ct)
    {
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();
        if (!await db.Products.AnyAsync(p => p.ShopId == shopId && p.Id == id, ct)) return NotFound();

        try
        {
            var alerts = await change();
            var product = await ProductsWithRecipe(shopId).SingleAsync(p => p.Id == id, ct);
            return new StockChangeResult<ProductDto>(ProductDto.From(product), alerts);
        }
        catch (InvalidStockRequestException ex)
        {
            return Invalid(ex.Message);
        }
        catch (StockConflictException ex)
        {
            return Conflict(new ProblemDetails { Title = "Stock changed at the same moment", Detail = ex.Message });
        }
    }

    /// <summary>Replaces the recipe. Every material must belong to this shop and appear once. Returns an error message or null.</summary>
    private async Task<string?> SetRecipeAsync(Product product, int shopId, IReadOnlyList<RecipeLine>? lines, CancellationToken ct)
    {
        lines ??= [];
        if (lines.Select(l => l.MaterialId).Distinct().Count() != lines.Count)
        {
            return "Each material can appear only once in a recipe.";
        }

        var ids = lines.Select(l => l.MaterialId).ToList();
        var materials = await db.Materials.Where(m => m.ShopId == shopId && ids.Contains(m.Id)).ToDictionaryAsync(m => m.Id, ct);
        if (materials.Count != ids.Count)
        {
            return "One or more materials don't exist in this shop.";
        }

        product.Materials.RemoveAll(pm => !ids.Contains(pm.MaterialId));
        foreach (var line in lines)
        {
            var existing = product.Materials.FirstOrDefault(pm => pm.MaterialId == line.MaterialId);
            if (existing is null)
            {
                product.Materials.Add(new ProductMaterial { Material = materials[line.MaterialId], MaterialId = line.MaterialId, QuantityPerUnit = line.QuantityPerUnit });
            }
            else
            {
                existing.QuantityPerUnit = line.QuantityPerUnit;
            }
        }

        return null;
    }

    private static string? Clean(string? sku) => string.IsNullOrWhiteSpace(sku) ? null : sku.Trim();

    private BadRequestObjectResult Invalid(string message) =>
        BadRequest(new ValidationProblemDetails { Title = "Invalid request", Detail = message, Status = StatusCodes.Status400BadRequest });
}
