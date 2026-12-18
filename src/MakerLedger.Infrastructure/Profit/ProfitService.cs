using MakerLedger.Core.Entities;
using MakerLedger.Core.Fees;
using MakerLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MakerLedger.Infrastructure.Profit;

/// <summary>One line of an order or a "what if" price check.</summary>
public sealed record ScenarioLine(int? ProductId, int Quantity, decimal UnitPrice);

/// <summary>An order described by plain values: either a real order, or a what-if used to test a price.</summary>
public sealed record ProfitScenario(
    DateOnly OrderDate,
    string CurrencyCode,
    IReadOnlyList<ScenarioLine> Lines,
    decimal DiscountAmount,
    decimal ShippingCharged,
    decimal SalesTax,
    bool IsOffsiteAdsSale,
    decimal ShippingLabelCostCad);

/// <summary>Thrown when the request itself is wrong (e.g. a product from another shop). The API turns it into a 400.</summary>
public sealed class InvalidProfitRequestException(string message) : Exception(message);

/// <summary>
/// The "gatherer": collects everything the fee engine needs from the database and the exchange-rate provider,
/// then calls the pure FeeCalculator. Callers must already have checked the user owns the shop.
/// </summary>
public sealed class ProfitService(MakerLedgerDbContext db, IExchangeRateProvider exchangeRates, IOptions<FeeRates> defaultRates)
{
    /// <summary>The rates that applied to a shop on a date: its newest schedule starting on/before that date, else the app defaults.</summary>
    public async Task<FeeRates> GetRatesAsync(int shopId, DateOnly date, CancellationToken ct = default)
    {
        var schedule = await db.FeeSchedules
            .Where(f => f.ShopId == shopId && f.EffectiveFrom <= date)
            .OrderByDescending(f => f.EffectiveFrom)
            .FirstOrDefaultAsync(ct);

        return schedule?.ToRates() ?? defaultRates.Value;
    }

    public async Task<ProfitBreakdown> CalculateForOrderAsync(int orderId, CancellationToken ct = default)
    {
        var order = await db.Orders.AsNoTracking()
            .Include(o => o.Items)
            .SingleOrDefaultAsync(o => o.Id == orderId, ct)
            ?? throw new InvalidProfitRequestException($"Order {orderId} doesn't exist.");

        return await CalculateAsync(order.ShopId, ToScenario(order), ct);
    }

    public async Task<ProfitBreakdown> CalculateAsync(int shopId, ProfitScenario scenario, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        if (scenario.Lines.Count == 0)
        {
            throw new InvalidProfitRequestException("Add at least one line.");
        }

        var materialCostCad = await MaterialCostAsync(shopId, scenario.Lines, ct);
        var rates = await GetRatesAsync(shopId, scenario.OrderDate, ct);

        decimal rateToCad, usdToCad;
        try
        {
            rateToCad = await exchangeRates.GetRateToCadAsync(scenario.CurrencyCode, scenario.OrderDate, ct);
            usdToCad = await exchangeRates.GetRateToCadAsync("USD", scenario.OrderDate, ct);
        }
        catch (ExchangeRateUnavailableException ex)
        {
            throw new InvalidProfitRequestException(ex.Message);
        }

        try
        {
            return FeeCalculator.Calculate(ToInput(scenario, materialCostCad, rates, rateToCad, usdToCad));
        }
        catch (ArgumentException ex)
        {
            throw new InvalidProfitRequestException(ex.Message);
        }
    }

    /// <summary>Turns an order (or what-if) into fee-engine input. Shared with the reports, so both always agree.</summary>
    public static FeeCalculationInput ToInput(ProfitScenario scenario, decimal materialCostCad, FeeRates rates, decimal rateToCad, decimal usdToCad)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        return new FeeCalculationInput
        {
            CurrencyCode = scenario.CurrencyCode.ToUpperInvariant(),
            ItemsSubtotal = scenario.Lines.Sum(l => l.UnitPrice * l.Quantity) - scenario.DiscountAmount,
            ShippingCharged = scenario.ShippingCharged,
            SalesTax = scenario.SalesTax,
            TotalQuantity = scenario.Lines.Sum(l => l.Quantity),
            IsOffsiteAdsSale = scenario.IsOffsiteAdsSale,
            MaterialCostCad = materialCostCad,
            ShippingLabelCostCad = scenario.ShippingLabelCostCad,
            RateToCad = rateToCad,
            UsdToCad = usdToCad,
            Rates = rates,
        };
    }

    /// <summary>The order's values as a scenario (the same shape the price checker uses).</summary>
    public static ProfitScenario ToScenario(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return new ProfitScenario(
            order.OrderDate,
            order.CurrencyCode,
            order.Items.Select(i => new ScenarioLine(i.ProductId, i.Quantity, i.UnitPrice)).ToList(),
            order.DiscountAmount,
            order.ShippingCharged,
            order.SalesTax,
            order.IsOffsiteAdsSale,
            order.ShippingLabelCostCad ?? 0m);
    }

    /// <summary>Materials used = for each line, quantity x the product's recipe cost. Lines with no product cost nothing.</summary>
    private async Task<decimal> MaterialCostAsync(int shopId, IReadOnlyList<ScenarioLine> lines, CancellationToken ct)
    {
        var productIds = lines.Where(l => l.ProductId.HasValue).Select(l => l.ProductId!.Value).Distinct().ToList();
        if (productIds.Count == 0)
        {
            return 0m;
        }

        var products = await db.Products.AsNoTracking()
            .Where(p => p.ShopId == shopId && productIds.Contains(p.Id))
            .Include(p => p.Materials).ThenInclude(pm => pm.Material)
            .ToDictionaryAsync(p => p.Id, ct);

        var missing = productIds.Where(id => !products.ContainsKey(id)).ToList();
        if (missing.Count > 0)
        {
            throw new InvalidProfitRequestException($"Product(s) {string.Join(", ", missing)} don't belong to this shop.");
        }

        return lines
            .Where(l => l.ProductId.HasValue)
            .Sum(l => l.Quantity * products[l.ProductId!.Value].MaterialCostPerUnitCad);
    }
}
