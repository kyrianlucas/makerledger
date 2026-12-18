using MakerLedger.Core.Fees;

namespace MakerLedger.Core.Reports;

/// <summary>Money totals in CAD. Profit = revenue - fees - materials - postage. Sales tax isn't revenue, so it's not here.</summary>
public sealed record ProfitTotals(
    int Orders,
    int UnitsSold,
    decimal RevenueCad,
    decimal FeesCad,
    decimal MaterialsCad,
    decimal PostageCad,
    decimal ProfitCad,
    decimal? MarginPercent)
{
    public static readonly ProfitTotals Zero = new(0, 0, 0, 0, 0, 0, 0, null);

    public static decimal? Margin(decimal profit, decimal revenue) =>
        revenue == 0 ? null : Math.Round(profit / revenue * 100m, 2, MidpointRounding.AwayFromZero);

    public static ProfitTotals Sum(int orders, int units, decimal revenue, decimal fees, decimal materials, decimal postage)
    {
        var profit = revenue - fees - materials - postage;
        return new ProfitTotals(orders, units, revenue, fees, materials, postage, profit, Margin(profit, revenue));
    }
}

/// <summary>Which shops and dates a report covers, and anything it couldn't include.</summary>
public sealed record ReportScope(
    IReadOnlyList<int> ShopIds,
    DateOnly From,
    DateOnly To,
    int OrdersMissingExchangeRate,
    IReadOnlyList<string> Warnings);

/// <summary>Headline numbers for the dashboard, with fees broken down by type.</summary>
public sealed record SummaryReport(ReportScope Scope, ProfitTotals Totals, IReadOnlyDictionary<FeeType, decimal> FeesByType);

/// <summary>One bucket of the revenue-vs-profit chart.</summary>
public sealed record TimePoint(DateOnly PeriodStart, ProfitTotals Totals);

public sealed record TimeSeriesReport(ReportScope Scope, ReportGrouping GroupBy, IReadOnlyList<TimePoint> Points);

/// <summary>A product's results. ProductId is null for sold items that matched no product (shown by SKU or name).</summary>
public sealed record ProductMargin(int? ProductId, int? ShopId, string Name, string? Sku, ProfitTotals Totals);

/// <summary>
/// All products ranked by margin (best first), plus the top and bottom few for the dashboard.
/// Best/Worst skip items with no product: their material cost is unknown, so their margin would flatter them.
/// </summary>
public sealed record ProductMarginReport(
    ReportScope Scope,
    IReadOnlyList<ProductMargin> Products,
    IReadOnlyList<ProductMargin> Best,
    IReadOnlyList<ProductMargin> Worst);
