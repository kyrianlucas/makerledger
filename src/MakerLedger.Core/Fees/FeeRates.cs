namespace MakerLedger.Core.Fees;

/// <summary>
/// Every number the fee engine needs. Rates are fractions: 0.065 means 6.5%.
/// Defaults live in appsettings.json ("EtsyFeeDefaults"); each shop can save its own dated versions (FeeSchedule).
/// </summary>
public sealed record FeeRates
{
    /// <summary>Listing / auto-renew fee per unit sold, in USD (Etsy bills it in USD and converts).</summary>
    public decimal ListingFeeUsd { get; init; }

    /// <summary>Charged on item price (after discounts) + shipping the buyer paid.</summary>
    public decimal TransactionFeeRate { get; init; }

    /// <summary>Payment processing: this % of the buyer's FULL total (items + shipping + tax) ...</summary>
    public decimal ProcessingFeeRate { get; init; }

    /// <summary>... plus this fixed amount per order, in CAD (your payment account currency).</summary>
    public decimal ProcessingFeeFixedCad { get; init; }

    /// <summary>Country-specific regulatory operating fee, on item price + shipping.</summary>
    public decimal RegulatoryFeeRate { get; init; }

    /// <summary>Offsite Ads fee, only for sales that came from an Etsy ad. On item price + shipping.</summary>
    public decimal OffsiteAdsFeeRate { get; init; }

    /// <summary>Etsy never charges more than this per order for Offsite Ads, in USD.</summary>
    public decimal OffsiteAdsFeeCapUsd { get; init; }

    /// <summary>Charged when the order's currency isn't CAD (your payment account currency). On item price + shipping.</summary>
    public decimal CurrencyConversionFeeRate { get; init; }

    /// <summary>
    /// Sales tax YOU pay on Etsy's fees (GST/HST in Canada). 0 if you claim it back as a GST registrant.
    /// Applied to the total of all fees above.
    /// </summary>
    public decimal TaxOnFeesRate { get; init; }

    /// <summary>Returns a list of problems (empty when the rates make sense).</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();

        void Rate(decimal value, string name)
        {
            if (value is < 0 or > 1)
            {
                problems.Add($"{name} must be between 0 and 1 (e.g. 0.065 for 6.5%).");
            }
        }

        void Amount(decimal value, string name)
        {
            if (value < 0)
            {
                problems.Add($"{name} can't be negative.");
            }
        }

        Rate(TransactionFeeRate, nameof(TransactionFeeRate));
        Rate(ProcessingFeeRate, nameof(ProcessingFeeRate));
        Rate(RegulatoryFeeRate, nameof(RegulatoryFeeRate));
        Rate(OffsiteAdsFeeRate, nameof(OffsiteAdsFeeRate));
        Rate(CurrencyConversionFeeRate, nameof(CurrencyConversionFeeRate));
        Rate(TaxOnFeesRate, nameof(TaxOnFeesRate));
        Amount(ListingFeeUsd, nameof(ListingFeeUsd));
        Amount(ProcessingFeeFixedCad, nameof(ProcessingFeeFixedCad));
        Amount(OffsiteAdsFeeCapUsd, nameof(OffsiteAdsFeeCapUsd));

        return problems;
    }
}
