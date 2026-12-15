using System.Globalization;

namespace MakerLedger.Core.Fees;

/// <summary>
/// Turns one order into a full profit breakdown in CAD.
///
/// How it works, step by step:
///   1. "Sale amount" = items (after discounts) + shipping. Most Etsy fees are a % of this.
///      Sales tax is NOT revenue: Etsy collects it for the government.
///   2. Each fee is worked out in the order's currency, converted to CAD, then rounded to the cent.
///   3. Profit = revenue - all fees - materials - postage.
///
/// It's a pure function: same input, same output, no database or internet. That makes it easy to test.
/// </summary>
public static class FeeCalculator
{
    private static readonly CultureInfo Money = CultureInfo.InvariantCulture;

    public static ProfitBreakdown Calculate(FeeCalculationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        Validate(input);

        var rates = input.Rates;
        var fx = input.RateToCad;
        var saleAmount = input.ItemsSubtotal + input.ShippingCharged;          // in the order's currency
        var buyerTotal = saleAmount + input.SalesTax;                          // what the buyer actually paid
        var isForeignCurrency = !string.Equals(input.CurrencyCode, ReportingCurrency.Code, StringComparison.OrdinalIgnoreCase);
        var saleText = $"{Format(saleAmount)} {input.CurrencyCode} (items + shipping)";

        var fees = new List<FeeLine>
        {
            Line(FeeType.Listing,
                input.TotalQuantity * rates.ListingFeeUsd * input.UsdToCad,
                $"{input.TotalQuantity} unit(s) x {Format(rates.ListingFeeUsd)} USD renewal"),

            Line(FeeType.Transaction,
                rates.TransactionFeeRate * saleAmount * fx,
                $"{Percent(rates.TransactionFeeRate)} of {saleText}"),

            Line(FeeType.Processing,
                (rates.ProcessingFeeRate * buyerTotal * fx) + rates.ProcessingFeeFixedCad,
                $"{Percent(rates.ProcessingFeeRate)} of {Format(buyerTotal)} {input.CurrencyCode} (incl. tax) + {Format(rates.ProcessingFeeFixedCad)} CAD"),

            Line(FeeType.Regulatory,
                rates.RegulatoryFeeRate * saleAmount * fx,
                $"{Percent(rates.RegulatoryFeeRate)} of {saleText}"),
        };

        if (input.IsOffsiteAdsSale)
        {
            var uncapped = rates.OffsiteAdsFeeRate * saleAmount * fx;
            var capCad = rates.OffsiteAdsFeeCapUsd * input.UsdToCad;
            fees.Add(uncapped > capCad
                ? Line(FeeType.OffsiteAds, capCad, $"{Percent(rates.OffsiteAdsFeeRate)} of {saleText}, capped at {Format(rates.OffsiteAdsFeeCapUsd)} USD")
                : Line(FeeType.OffsiteAds, uncapped, $"{Percent(rates.OffsiteAdsFeeRate)} of {saleText}"));
        }

        if (isForeignCurrency)
        {
            fees.Add(Line(FeeType.CurrencyConversion,
                rates.CurrencyConversionFeeRate * saleAmount * fx,
                $"{Percent(rates.CurrencyConversionFeeRate)} of {saleText}, converted to CAD"));
        }

        var feesBeforeTax = fees.Sum(f => f.AmountCad);
        fees.Add(Line(FeeType.TaxOnFees,
            rates.TaxOnFeesRate * feesBeforeTax,
            $"{Percent(rates.TaxOnFeesRate)} tax on {Format(feesBeforeTax)} CAD of fees"));

        fees.RemoveAll(f => f.AmountCad == 0m);

        var revenueCad = RoundToCents(saleAmount * fx);
        var totalFees = fees.Sum(f => f.AmountCad);
        var materials = RoundToCents(input.MaterialCostCad);
        var postage = RoundToCents(input.ShippingLabelCostCad);
        var profit = revenueCad - totalFees - materials - postage;
        decimal? margin = revenueCad == 0m ? null : Math.Round(profit / revenueCad * 100m, 2, MidpointRounding.AwayFromZero);

        return new ProfitBreakdown(revenueCad, fees, totalFees, materials, postage, profit, margin, fx);
    }

    /// <summary>Money is rounded to the cent, with half-cents rounding up (6.565 -> 6.57), like a receipt.</summary>
    public static decimal RoundToCents(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    private static FeeLine Line(FeeType type, decimal amountCad, string explanation) =>
        new(type, RoundToCents(amountCad), explanation);

    private static void Validate(FeeCalculationInput input)
    {
        var problems = input.Rates.Validate().ToList();

        if (input.TotalQuantity < 0) problems.Add("TotalQuantity can't be negative.");
        if (input.RateToCad <= 0) problems.Add("RateToCad must be greater than 0 (is the exchange rate missing?).");
        if (input.UsdToCad <= 0) problems.Add("UsdToCad must be greater than 0 (is the exchange rate missing?).");
        if (input.ItemsSubtotal < 0 || input.ShippingCharged < 0 || input.SalesTax < 0)
        {
            problems.Add("Order amounts can't be negative.");
        }

        if (problems.Count > 0)
        {
            throw new ArgumentException(string.Join(" ", problems), nameof(input));
        }
    }

    private static string Format(decimal amount) => amount.ToString("0.00", Money);

    private static string Percent(decimal rate) => (rate * 100m).ToString("0.##", Money) + "%";
}
