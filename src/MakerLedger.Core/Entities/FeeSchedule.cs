using MakerLedger.Core.Fees;

namespace MakerLedger.Core.Entities;

/// <summary>
/// A shop's fee rates from a given date onward. Etsy changes its fees, so instead of editing old numbers
/// you add a new schedule: orders before EffectiveFrom keep using the older rates, so past profit never changes.
/// A shop with no schedule uses the defaults from appsettings.json.
/// </summary>
public class FeeSchedule
{
    public int Id { get; set; }

    public int ShopId { get; set; }
    public Shop? Shop { get; set; }

    /// <summary>First order date these rates apply to.</summary>
    public DateOnly EffectiveFrom { get; set; }

    public decimal ListingFeeUsd { get; set; }
    public decimal TransactionFeeRate { get; set; }
    public decimal ProcessingFeeRate { get; set; }
    public decimal ProcessingFeeFixedCad { get; set; }
    public decimal RegulatoryFeeRate { get; set; }
    public decimal OffsiteAdsFeeRate { get; set; }
    public decimal OffsiteAdsFeeCapUsd { get; set; }
    public decimal CurrencyConversionFeeRate { get; set; }
    public decimal TaxOnFeesRate { get; set; }

    /// <summary>Optional note, e.g. "Etsy raised processing fee, Feb 2027".</summary>
    public string? Note { get; set; }

    public FeeRates ToRates() => new()
    {
        ListingFeeUsd = ListingFeeUsd,
        TransactionFeeRate = TransactionFeeRate,
        ProcessingFeeRate = ProcessingFeeRate,
        ProcessingFeeFixedCad = ProcessingFeeFixedCad,
        RegulatoryFeeRate = RegulatoryFeeRate,
        OffsiteAdsFeeRate = OffsiteAdsFeeRate,
        OffsiteAdsFeeCapUsd = OffsiteAdsFeeCapUsd,
        CurrencyConversionFeeRate = CurrencyConversionFeeRate,
        TaxOnFeesRate = TaxOnFeesRate,
    };

    public void SetRates(FeeRates rates)
    {
        ArgumentNullException.ThrowIfNull(rates);
        ListingFeeUsd = rates.ListingFeeUsd;
        TransactionFeeRate = rates.TransactionFeeRate;
        ProcessingFeeRate = rates.ProcessingFeeRate;
        ProcessingFeeFixedCad = rates.ProcessingFeeFixedCad;
        RegulatoryFeeRate = rates.RegulatoryFeeRate;
        OffsiteAdsFeeRate = rates.OffsiteAdsFeeRate;
        OffsiteAdsFeeCapUsd = rates.OffsiteAdsFeeCapUsd;
        CurrencyConversionFeeRate = rates.CurrencyConversionFeeRate;
        TaxOnFeesRate = rates.TaxOnFeesRate;
    }
}
