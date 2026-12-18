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

/// <summary>Supplies used to make products (beads, watch faces, boxes...). Someone else's shop or material answers 404.</summary>
[ApiController]
[Authorize]
[Route("api/shops/{shopId:int}/materials")]
[LiveUpdates(LiveArea.Materials)]
public sealed class MaterialsController(MakerLedgerDbContext db, InventoryService inventory) : ControllerBase
{
    /// <summary>Filter and sort the Materials table FIRST, then call this: EF can't translate filters on the DTO into SQL.</summary>
    private IQueryable<MaterialDto> ToDtos(IQueryable<Material> materials) =>
        materials.Select(m => new MaterialDto(
            m.Id, m.Name, m.Unit, m.UnitCostCad, m.StockQuantity, m.LowStockThreshold, m.StockCountedOn,
            m.LowStockThreshold != null && m.StockQuantity <= m.LowStockThreshold,
            db.ProductMaterials.Count(pm => pm.MaterialId == m.Id)));

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<MaterialDto>>> GetAll(int shopId, CancellationToken ct)
    {
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();
        return await ToDtos(db.Materials.Where(m => m.ShopId == shopId).OrderBy(m => m.Name)).ToListAsync(ct);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<MaterialDto>> GetById(int shopId, int id, CancellationToken ct)
    {
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();
        var material = await ToDtos(db.Materials.Where(m => m.ShopId == shopId && m.Id == id)).SingleOrDefaultAsync(ct);
        return material is null ? NotFound() : material;
    }

    [HttpPost]
    public async Task<ActionResult<MaterialDto>> Create(int shopId, CreateMaterialRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();

        var name = request.Name.Trim();
        if (await db.Materials.AnyAsync(m => m.ShopId == shopId && m.Name == name, ct))
        {
            return Conflict(new ProblemDetails { Title = $"This shop already has a material called '{name}'." });
        }

        var material = new Material
        {
            ShopId = shopId,
            Name = name,
            Unit = request.Unit.Trim(),
            UnitCostCad = request.UnitCostCad,
            LowStockThreshold = request.LowStockThreshold,
        };
        db.Materials.Add(material);
        await db.SaveChangesAsync(ct);

        // Starting stock goes through a Count, so it shows in the stock history.
        await inventory.AdjustMaterialAsync(material.Id, StockAdjustmentKind.Count, request.StockQuantity, null, "Starting stock", ct);

        return CreatedAtAction(nameof(GetById), new { shopId, id = material.Id }, await ToDtos(db.Materials.Where(m => m.Id == material.Id)).SingleAsync(ct));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<MaterialDto>> Update(int shopId, int id, UpdateMaterialRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();

        var material = await db.Materials.SingleOrDefaultAsync(m => m.ShopId == shopId && m.Id == id, ct);
        if (material is null) return NotFound();

        var name = request.Name.Trim();
        if (await db.Materials.AnyAsync(m => m.ShopId == shopId && m.Id != id && m.Name == name, ct))
        {
            return Conflict(new ProblemDetails { Title = $"This shop already has a material called '{name}'." });
        }

        material.Name = name;
        material.Unit = request.Unit.Trim();
        material.UnitCostCad = request.UnitCostCad; // future profit calculations use the new cost
        material.LowStockThreshold = request.LowStockThreshold;
        await db.SaveChangesAsync(ct);

        return await ToDtos(db.Materials.Where(m => m.Id == id)).SingleAsync(ct);
    }

    /// <summary>A material that a product's recipe still uses can't be deleted (remove it from the recipe first).</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int shopId, int id, CancellationToken ct)
    {
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();

        var material = await db.Materials.SingleOrDefaultAsync(m => m.ShopId == shopId && m.Id == id, ct);
        if (material is null) return NotFound();

        if (await db.ProductMaterials.AnyAsync(pm => pm.MaterialId == id, ct))
        {
            return Conflict(new ProblemDetails { Title = "A product's recipe still uses this material. Remove it from the recipe first." });
        }

        db.StockMovements.RemoveRange(await db.StockMovements.Where(m => m.MaterialId == id).ToListAsync(ct));
        db.Materials.Remove(material);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Restock (add, e.g. you bought 50 clasps) or Count (set, after counting the drawer).</summary>
    [HttpPost("{id:int}/stock")]
    public async Task<ActionResult<StockChangeResult<MaterialDto>>> AdjustStock(int shopId, int id, StockAdjustmentRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();
        if (!await db.Materials.AnyAsync(m => m.ShopId == shopId && m.Id == id, ct)) return NotFound();

        try
        {
            var alerts = await inventory.AdjustMaterialAsync(id, request.Kind, request.Quantity, request.CountedOn, request.Note, ct);
            return new StockChangeResult<MaterialDto>(await ToDtos(db.Materials.Where(m => m.Id == id)).SingleAsync(ct), alerts);
        }
        catch (InvalidStockRequestException ex)
        {
            return BadRequest(new ValidationProblemDetails { Title = "Invalid request", Detail = ex.Message, Status = StatusCodes.Status400BadRequest });
        }
        catch (StockConflictException ex)
        {
            return Conflict(new ProblemDetails { Title = "Stock changed at the same moment", Detail = ex.Message });
        }
    }
}
