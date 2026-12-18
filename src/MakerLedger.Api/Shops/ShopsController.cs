using MakerLedger.Api.Auth;
using MakerLedger.Core.Entities;
using MakerLedger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MakerLedger.Api.Live;

namespace MakerLedger.Api.Shops;

/// <summary>
/// CRUD for the logged-in user's shops.
/// Security rule: EVERY query starts from OwnedShops(), so a user can never read or change someone else's shop.
/// Someone else's shop answers 404 (not 403), so the API doesn't even reveal that the id exists.
/// </summary>
[ApiController]
[Route("api/shops")]
[Authorize]
[LiveUpdates(LiveArea.Shops)]
public sealed class ShopsController(MakerLedgerDbContext db) : ControllerBase
{
    private IQueryable<Shop> OwnedShops() => db.Shops.Where(s => s.OwnerId == User.GetUserId());

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ShopDto>>> GetAll(CancellationToken ct)
    {
        var shops = await OwnedShops()
            .OrderBy(s => s.Name)
            .Select(s => new ShopDto(s.Id, s.Name, s.CurrencyCode, s.EtsyShopId, s.CreatedAt, s.Products.Count))
            .ToListAsync(ct);

        return shops;
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ShopDto>> GetById(int id, CancellationToken ct)
    {
        var shop = await OwnedShops()
            .Where(s => s.Id == id)
            .Select(s => new ShopDto(s.Id, s.Name, s.CurrencyCode, s.EtsyShopId, s.CreatedAt, s.Products.Count))
            .SingleOrDefaultAsync(ct);

        return shop is null ? NotFound() : shop;
    }

    [HttpPost]
    public async Task<ActionResult<ShopDto>> Create(SaveShopRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var name = request.Name.Trim();

        if (await OwnedShops().AnyAsync(s => s.Name == name, ct))
        {
            return Conflict(new ProblemDetails { Title = $"You already have a shop called '{name}'." });
        }

        var shop = new Shop
        {
            OwnerId = User.GetUserId(),
            Name = name,
            CurrencyCode = request.CurrencyCode.ToUpperInvariant(),
            EtsyShopId = request.EtsyShopId,
            CreatedAt = DateTimeOffset.UtcNow,
        };

        db.Shops.Add(shop);
        await db.SaveChangesAsync(ct);

        var dto = new ShopDto(shop.Id, shop.Name, shop.CurrencyCode, shop.EtsyShopId, shop.CreatedAt, 0);
        return CreatedAtAction(nameof(GetById), new { id = shop.Id }, dto);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ShopDto>> Update(int id, SaveShopRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var shop = await OwnedShops().SingleOrDefaultAsync(s => s.Id == id, ct);
        if (shop is null)
        {
            return NotFound();
        }

        var name = request.Name.Trim();
        if (await OwnedShops().AnyAsync(s => s.Id != id && s.Name == name, ct))
        {
            return Conflict(new ProblemDetails { Title = $"You already have a shop called '{name}'." });
        }

        shop.Name = name;
        shop.CurrencyCode = request.CurrencyCode.ToUpperInvariant();
        shop.EtsyShopId = request.EtsyShopId;
        await db.SaveChangesAsync(ct);

        var productCount = await db.Products.CountAsync(p => p.ShopId == id, ct);
        return new ShopDto(shop.Id, shop.Name, shop.CurrencyCode, shop.EtsyShopId, shop.CreatedAt, productCount);
    }

    /// <summary>Deletes the shop and everything in it (products, materials, orders).</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        // ExecuteDeleteAsync = one DELETE statement; the database's cascade rules remove the shop's data.
        var deleted = await OwnedShops().Where(s => s.Id == id).ExecuteDeleteAsync(ct);
        return deleted == 0 ? NotFound() : NoContent();
    }
}
