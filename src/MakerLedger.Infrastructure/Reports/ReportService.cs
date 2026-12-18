using MakerLedger.Core.Entities;
using MakerLedger.Core.Fees;
using MakerLedger.Core.Reports;
using MakerLedger.Infrastructure.Persistence;
using MakerLedger.Infrastructure.Profit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MakerLedger.Infrastructure.Reports;

/// <summary>The request itself is wrong (dates reversed, range too long). The API answers 400.</summary>
public sealed class InvalidReportRequestException(string message) : Exception(message);

/// <summary>
/// Builds the dashboard reports. Every order is valued with the SAME fee engine as the single-order profit endpoint,
/// then the results are added up by period or by product. All money is CAD, so several shops can be combined.
///
/// To stay fast for a year of orders it loads everything in a handful of queries (orders, products, fee schedules)
/// and asks for exchange rates once per currency for the whole date range, instead of once per order.
/// Callers must pass only shops the user owns.
/// </summary>
public sealed class ReportService(MakerLedgerDbContext db, IExchangeRateProvider exchangeRates, IOptions<FeeRates> defaultRates)
{
    public const int MaxRangeDays = 5 * 366;
    public const int MaxDailyPoints = 366;
    public const int BestWorstCount = 5;

    public async Task<SummaryReport> GetSummaryAsync(IReadOnlyList<int> shopIds, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var data = await LoadAsync(shopIds, from, to, ct);

        var feesByType = data.Orders
            .SelectMany(o => o.Profit.Fees)
            .GroupBy(f => f.Type)
            .OrderBy(g => g.Key)
            .ToDictionary(g => g.Key, g => g.Sum(f => f.AmountCad));

        return new SummaryReport(data.Scope, Totals(data.Orders), feesByType);
    }

    public async Task<TimeSeriesReport> GetProfitOverTimeAsync(
        IReadOnlyList<int> shopIds, DateOnly from, DateOnly to, ReportGrouping groupBy, CancellationToken ct = default)
    {
        if (groupBy == ReportGrouping.Day && to.DayNumber - from.DayNumber + 1 > MaxDailyPoints)
        {
            throw new InvalidReportRequestException($"Daily reports cover at most {MaxDailyPoints} days. Group by week or month for longer ranges.");
        }

        var data = await LoadAsync(shopIds, from, to, ct);
        var byPeriod = data.Orders.ToLookup(o => ReportPeriods.StartOf(o.Order.OrderDate, groupBy));

        var points = ReportPeriods.Between(from, to, groupBy)
            .Select(start => new TimePoint(start, Totals(byPeriod[start].ToList())))
            .ToList();

        return new TimeSeriesReport(data.Scope, groupBy, points);
    }

    public async Task<ProductMarginReport> GetProductMarginsAsync(IReadOnlyList<int> shopIds, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var data = await LoadAsync(shopIds, from, to, ct);

        var products = data.Orders
            .SelectMany(o => o.Lines.Select(l => (o.Order, Line: l)))
            .GroupBy(x => x.Line.Key)
            .Select(g =>
            {
                var totals = ProfitTotals.Sum(
                    g.Select(x => x.Order.Id).Distinct().Count(),
                    g.Sum(x => x.Line.Quantity),
                    g.Sum(x => x.Line.RevenueCad),
                    g.Sum(x => x.Line.FeesCad),
                    g.Sum(x => x.Line.MaterialsCad),
                    g.Sum(x => x.Line.PostageCad));

                if (data.Products.TryGetValue(g.Key, out var product))
                {
                    return new ProductMargin(product.Id, product.ShopId, product.Name, product.Sku, totals);
                }

                // Sold, but matched no product: show it by SKU or name so it isn't silently hidden.
                var item = g.First().Order.Items.First(i => LineKey(i) == g.Key);
                return new ProductMargin(null, g.First().Order.ShopId, item.ItemName, item.Sku, totals);
            })
            .OrderByDescending(p => p.Totals.MarginPercent.HasValue)
            .ThenByDescending(p => p.Totals.MarginPercent)
            .ThenByDescending(p => p.Totals.ProfitCad)
            .ToList();

        // Best/worst only rank real products: an unmatched item's material cost is unknown (counted as 0),
        // so its margin looks better than it really is and would push real products off the list.
        var ranked = products.Where(p => p.ProductId is not null && p.Totals.MarginPercent.HasValue).ToList();
        return new ProductMarginReport(
            data.Scope,
            products,
            ranked.Take(BestWorstCount).ToList(),
            ranked.AsEnumerable().Reverse().Take(BestWorstCount).ToList());
    }

    private sealed record ValuedOrder(Order Order, ProfitBreakdown Profit, IReadOnlyList<AllocatedProfit> Lines);

    private sealed record LoadedData(ReportScope Scope, List<ValuedOrder> Orders, Dictionary<string, Product> Products);

    private static string LineKey(OrderItem item) =>
        item.ProductId is int id ? id.ToString(System.Globalization.CultureInfo.InvariantCulture) : "unmatched:" + (item.Sku ?? item.ItemName);

    private static ProfitTotals Totals(List<ValuedOrder> orders) =>
        orders.Count == 0 ? ProfitTotals.Zero : ProfitTotals.Sum(
            orders.Count,
            orders.Sum(o => o.Order.Items.Sum(i => i.Quantity)),
            orders.Sum(o => o.Profit.RevenueCad),
            orders.Sum(o => o.Profit.TotalFeesCad),
            orders.Sum(o => o.Profit.MaterialCostCad),
            orders.Sum(o => o.Profit.ShippingLabelCostCad));

    private async Task<LoadedData> LoadAsync(IReadOnlyList<int> shopIds, DateOnly from, DateOnly to, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(shopIds);
        if (from > to)
        {
            throw new InvalidReportRequestException("'from' must be on or before 'to'.");
        }

        if (to.DayNumber - from.DayNumber + 1 > MaxRangeDays)
        {
            throw new InvalidReportRequestException("Reports cover at most 5 years.");
        }

        var ids = shopIds.Distinct().ToList();

        var orders = await db.Orders.AsNoTracking()
            .Include(o => o.Items)
            .Where(o => ids.Contains(o.ShopId) && o.OrderDate >= from && o.OrderDate <= to)
            .OrderBy(o => o.OrderDate).ThenBy(o => o.Id)
            .ToListAsync(ct);

        var products = await db.Products.AsNoTracking()
            .Include(p => p.Materials).ThenInclude(pm => pm.Material)
            .Where(p => ids.Contains(p.ShopId))
            .ToDictionaryAsync(p => p.Id, ct);

        var schedules = (await db.FeeSchedules.AsNoTracking().Where(f => ids.Contains(f.ShopId)).ToListAsync(ct))
            .ToLookup(f => f.ShopId);

        // One exchange-rate lookup per currency for the whole range. USD is always needed: the listing fee is in USD.
        var rates = new Dictionary<string, IReadOnlyDictionary<DateOnly, decimal>>(StringComparer.OrdinalIgnoreCase);
        if (orders.Count > 0)
        {
            foreach (var currency in orders.Select(o => o.CurrencyCode.ToUpperInvariant()).Append("USD").Distinct())
            {
                rates[currency] = await exchangeRates.GetDailyRatesToCadAsync(currency, from, to, ct);
            }
        }

        var valued = new List<ValuedOrder>(orders.Count);
        var missingRate = 0;
        foreach (var order in orders)
        {
            if (!rates[order.CurrencyCode].TryGetValue(order.OrderDate, out var rateToCad)
                || !rates["USD"].TryGetValue(order.OrderDate, out var usdToCad))
            {
                missingRate++;
                continue;
            }

            decimal CostOf(OrderItem i) =>
                i.ProductId is int id && products.TryGetValue(id, out var p) ? i.Quantity * p.MaterialCostPerUnitCad : 0m;

            var feeRates = schedules[order.ShopId]
                .Where(s => s.EffectiveFrom <= order.OrderDate)
                .MaxBy(s => s.EffectiveFrom)?.ToRates() ?? defaultRates.Value;

            var profit = FeeCalculator.Calculate(
                ProfitService.ToInput(ProfitService.ToScenario(order), order.Items.Sum(CostOf), feeRates, rateToCad, usdToCad));

            var lines = ProfitAllocator.Allocate(profit, order.Items
                .OrderBy(i => i.Id)
                .Select(i => new AllocationLine(LineKey(i), i.Quantity, i.UnitPrice * i.Quantity, CostOf(i)))
                .ToList());

            valued.Add(new ValuedOrder(order, profit, lines));
        }

        var warnings = new List<string>();
        if (missingRate > 0)
        {
            warnings.Add($"{missingRate} order(s) left out: no exchange rate for their date (the Bank of Canada may be unreachable). Try again later.");
        }

        var scope = new ReportScope(ids, from, to, missingRate, warnings);
        var productsByKey = products.Values.ToDictionary(p => p.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return new LoadedData(scope, valued, productsByKey);
    }
}
