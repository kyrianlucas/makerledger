namespace MakerLedger.Core.Fees;

/// <summary>The currency all profit is reported in (your Etsy payment account currency).</summary>
public static class ReportingCurrency
{
    public const string Code = "CAD";
}

/// <summary>
/// Everything about ONE order that the fee engine needs. Plain numbers only: no database, no internet.
/// That's what makes the engine easy to test with hand-checked examples.
/// </summary>
public sealed record FeeCalculationInput
{
    /// <summary>Currency the buyer paid in, e.g. "USD".</summary>
    public required string CurrencyCode { get; init; }

    /// <summary>Item prices after discounts, in the order's currency.</summary>
    public decimal ItemsSubtotal { get; init; }

    /// <summary>Shipping the buyer paid you, in the order's currency.</summary>
    public decimal ShippingCharged { get; init; }

    /// <summary>Sales tax the buyer paid (Etsy passes it to the government). In the order's currency.</summary>
    public decimal SalesTax { get; init; }

    /// <summary>Units sold across all lines (each unit triggers a listing renewal fee).</summary>
    public int TotalQuantity { get; init; }

    public bool IsOffsiteAdsSale { get; init; }

    /// <summary>Cost of materials used for this order, already in CAD.</summary>
    public decimal MaterialCostCad { get; init; }

    /// <summary>What you paid for postage, in CAD.</summary>
    public decimal ShippingLabelCostCad { get; init; }

    /// <summary>1 unit of the order's currency = this many CAD on the order date (1 for CAD orders).</summary>
    public decimal RateToCad { get; init; } = 1m;

    /// <summary>1 USD = this many CAD on the order date. Needed because Etsy bills some fees in USD.</summary>
    public decimal UsdToCad { get; init; }

    public required FeeRates Rates { get; init; }
}

public enum FeeType
{
    Listing,
    Transaction,
    Processing,
    Regulatory,
    OffsiteAds,
    CurrencyConversion,
    TaxOnFees,
}

/// <summary>One fee, in CAD, with a plain-English explanation of how it was worked out.</summary>
public sealed record FeeLine(FeeType Type, decimal AmountCad, string Explanation);

/// <summary>The full "where did my money go" answer for one order. All amounts in CAD, rounded to cents.</summary>
public sealed record ProfitBreakdown(
    decimal RevenueCad,
    IReadOnlyList<FeeLine> Fees,
    decimal TotalFeesCad,
    decimal MaterialCostCad,
    decimal ShippingLabelCostCad,
    decimal ProfitCad,
    decimal? MarginPercent,
    decimal RateToCad);
