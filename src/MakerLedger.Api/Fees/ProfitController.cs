using System.ComponentModel.DataAnnotations;
using MakerLedger.Api.Auth;
using MakerLedger.Api.Shops;
using MakerLedger.Core.Fees;
using MakerLedger.Infrastructure.Persistence;
using MakerLedger.Infrastructure.Profit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Api.Fees;

public sealed record PreviewLine(
    int? ProductId,
    [Range(1, 10_000)] int Quantity,
    [Range(0, 1_000_000)] decimal UnitPrice);

/// <summary>"If I sold this, at this price, what would I actually keep?" Nothing is saved.</summary>
public sealed record ProfitPreviewRequest(
    [Required, MinLength(1)] IReadOnlyList<PreviewLine> Lines,
    [RegularExpression("^[A-Za-z]{3}$")] string? CurrencyCode,
    DateOnly? OrderDate,
    [Range(0, 1_000_000)] decimal DiscountAmount,
    [Range(0, 1_000_000)] decimal ShippingCharged,
    [Range(0, 1_000_000)] decimal SalesTax,
    bool IsOffsiteAdsSale,
    [Range(0, 1_000_000)] decimal ShippingLabelCostCad);

[ApiController]
[Authorize]
public sealed class ProfitController(MakerLedgerDbContext db, ProfitService profit) : ControllerBase
{
    /// <summary>Profit calculator: try a price before you list it. Uses the shop's fee rates and today's exchange rate.</summary>
    [HttpPost("api/shops/{shopId:int}/profit/preview")]
    public async Task<ActionResult<ProfitBreakdown>> Preview(int shopId, ProfitPreviewRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var shopCurrency = await db.Shops
            .Where(s => s.Id == shopId && s.OwnerId == User.GetUserId())
            .Select(s => s.CurrencyCode)
            .SingleOrDefaultAsync(ct);
        if (shopCurrency is null) return NotFound();

        var scenario = new ProfitScenario(
            request.OrderDate ?? DateOnly.FromDateTime(DateTime.UtcNow),
            request.CurrencyCode ?? shopCurrency,
            request.Lines.Select(l => new ScenarioLine(l.ProductId, l.Quantity, l.UnitPrice)).ToList(),
            request.DiscountAmount,
            request.ShippingCharged,
            request.SalesTax,
            request.IsOffsiteAdsSale,
            request.ShippingLabelCostCad);

        return await RunAsync(() => profit.CalculateAsync(shopId, scenario, ct));
    }

    /// <summary>True profit for one imported order.</summary>
    [HttpGet("api/shops/{shopId:int}/orders/{orderId:int}/profit")]
    public async Task<ActionResult<ProfitBreakdown>> ForOrder(int shopId, int orderId, CancellationToken ct)
    {
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();
        if (!await db.Orders.AnyAsync(o => o.Id == orderId && o.ShopId == shopId, ct)) return NotFound();

        return await RunAsync(() => profit.CalculateForOrderAsync(orderId, ct));
    }

    private async Task<ActionResult<ProfitBreakdown>> RunAsync(Func<Task<ProfitBreakdown>> calculate)
    {
        try
        {
            return await calculate();
        }
        catch (InvalidProfitRequestException ex)
        {
            return ValidationProblem(new ValidationProblemDetails { Title = "Can't calculate profit", Detail = ex.Message });
        }
    }
}
