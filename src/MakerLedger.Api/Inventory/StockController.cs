using MakerLedger.Api.Auth;
using MakerLedger.Api.Shops;
using MakerLedger.Core.Inventory;
using MakerLedger.Infrastructure.Inventory;
using MakerLedger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Api.Inventory;

[ApiController]
[Authorize]
[Route("api/shops/{shopId:int}/stock")]
public sealed class StockController(MakerLedgerDbContext db, InventoryService inventory) : ControllerBase
{
    /// <summary>Everything that is low or out of stock right now, "Out" first.</summary>
    [HttpGet("alerts")]
    public async Task<ActionResult<IReadOnlyList<StockAlert>>> Alerts(int shopId, CancellationToken ct)
    {
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();
        return Ok(await inventory.GetCurrentAlertsAsync(shopId, ct));
    }

    /// <summary>Stock history, newest first. Filter by productId or materialId. At most 500 rows.</summary>
    [HttpGet("movements")]
    public async Task<ActionResult<IReadOnlyList<StockMovementDto>>> Movements(
        int shopId, int? productId = null, int? materialId = null, int take = 100, CancellationToken ct = default)
    {
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();

        var query = db.StockMovements.Where(m => m.ShopId == shopId);
        if (productId is not null) query = query.Where(m => m.ProductId == productId);
        if (materialId is not null) query = query.Where(m => m.MaterialId == materialId);

        return await query
            .OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id)
            .Take(Math.Clamp(take, 1, 500))
            .Select(m => new StockMovementDto(
                m.Id,
                m.CreatedAt,
                m.Reason,
                m.ProductId != null ? StockItemType.Product : StockItemType.Material,
                m.ProductId ?? m.MaterialId!.Value,
                m.ProductId != null ? m.Product!.Name : m.Material!.Name,
                m.Change,
                m.QuantityAfter,
                m.Order != null ? m.Order.EtsyOrderId : null,
                m.Note))
            .ToListAsync(ct);
    }
}
