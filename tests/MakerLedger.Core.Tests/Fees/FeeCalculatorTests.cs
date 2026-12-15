using MakerLedger.Core.Fees;

namespace MakerLedger.Core.Tests.Fees;

/// <summary>
/// Every expected number here was worked out BY HAND (shown in the comments), not copied from the code's output.
/// Rule used throughout: work in the order's currency, convert to CAD, then round each fee to the cent
/// (half-cents round up, e.g. 6.565 -> 6.57).
/// </summary>
public class FeeCalculatorTests
{
    // Etsy's 2026 rates for a Canadian payment account (the app's defaults).
    private static readonly FeeRates Etsy2026 = new()
    {
        ListingFeeUsd = 0.20m,
        TransactionFeeRate = 0.065m,
        ProcessingFeeRate = 0.03m,
        ProcessingFeeFixedCad = 0.25m,
        RegulatoryFeeRate = 0.005m,
        OffsiteAdsFeeRate = 0.15m,
        OffsiteAdsFeeCapUsd = 100m,
        CurrencyConversionFeeRate = 0.025m,
        TaxOnFeesRate = 0m,
    };

    private const decimal UsdToCad = 1.38m;

    /// <summary>A CA$89 jade watch + CA$12 shipping + CA$5.05 tax, paid in CAD, not from an ad.</summary>
    private static FeeCalculationInput CadWatchOrder(FeeRates? rates = null) => new()
    {
        CurrencyCode = "CAD",
        ItemsSubtotal = 89.00m,
        ShippingCharged = 12.00m,
        SalesTax = 5.05m,
        TotalQuantity = 1,
        MaterialCostCad = 16.60m,      // 18 beads x 0.375 + face 6.80 + clasp 1.15 + box 1.90
        ShippingLabelCostCad = 9.50m,
        RateToCad = 1m,
        UsdToCad = UsdToCad,
        Rates = rates ?? Etsy2026,
    };

    private static decimal Fee(ProfitBreakdown result, FeeType type) =>
        result.Fees.SingleOrDefault(f => f.Type == type)?.AmountCad ?? 0m;

    [Fact]
    public void CadPhysicalOrder_MatchesHandCalculation()
    {
        var result = FeeCalculator.Calculate(CadWatchOrder());

        // Revenue = items + shipping (tax is never your money) = 89 + 12 = 101.00
        Assert.Equal(101.00m, result.RevenueCad);

        Assert.Equal(6.57m, Fee(result, FeeType.Transaction));  // 6.5% x 101.00 = 6.565 -> 6.57
        Assert.Equal(3.43m, Fee(result, FeeType.Processing));   // 3% x 106.05 (incl. tax) = 3.1815 + 0.25 = 3.4315 -> 3.43
        Assert.Equal(0.51m, Fee(result, FeeType.Regulatory));   // 0.5% x 101.00 = 0.505 -> 0.51
        Assert.Equal(0.28m, Fee(result, FeeType.Listing));      // 0.20 USD x 1.38 = 0.276 -> 0.28
        Assert.Equal(0m, Fee(result, FeeType.CurrencyConversion)); // paid in CAD: no conversion
        Assert.Equal(0m, Fee(result, FeeType.OffsiteAds));         // not from an ad

        Assert.Equal(10.79m, result.TotalFeesCad);              // 6.57 + 3.43 + 0.51 + 0.28
        Assert.Equal(64.11m, result.ProfitCad);                 // 101.00 - 10.79 - 16.60 - 9.50
        Assert.Equal(63.48m, result.MarginPercent);             // 64.11 / 101.00 = 63.475...%
    }

    [Fact]
    public void UsdDigitalOrderFromOffsiteAd_IncludesConversionAndAdFees()
    {
        // Two US$12 digital prints, 10% coupon (-2.40), no shipping, no tax, sale came from an Offsite Ad.
        var input = new FeeCalculationInput
        {
            CurrencyCode = "USD",
            ItemsSubtotal = 21.60m,
            ShippingCharged = 0m,
            SalesTax = 0m,
            TotalQuantity = 2,
            IsOffsiteAdsSale = true,
            MaterialCostCad = 0m,        // digital: no materials
            ShippingLabelCostCad = 0m,   // digital: no postage
            RateToCad = 1.38m,
            UsdToCad = 1.38m,
            Rates = Etsy2026,
        };

        var result = FeeCalculator.Calculate(input);

        Assert.Equal(29.81m, result.RevenueCad);                     // 21.60 x 1.38 = 29.808 -> 29.81
        Assert.Equal(1.94m, Fee(result, FeeType.Transaction));        // 6.5% x 21.60 = 1.404 USD x 1.38 = 1.93752 -> 1.94
        Assert.Equal(1.14m, Fee(result, FeeType.Processing));         // 3% x 21.60 = 0.648 USD x 1.38 = 0.89424 + 0.25 = 1.14424 -> 1.14
        Assert.Equal(0.15m, Fee(result, FeeType.Regulatory));         // 0.5% x 21.60 = 0.108 USD x 1.38 = 0.14904 -> 0.15
        Assert.Equal(0.55m, Fee(result, FeeType.Listing));            // 2 units x 0.20 USD = 0.40 x 1.38 = 0.552 -> 0.55
        Assert.Equal(0.75m, Fee(result, FeeType.CurrencyConversion)); // 2.5% x 21.60 = 0.54 USD x 1.38 = 0.7452 -> 0.75
        Assert.Equal(4.47m, Fee(result, FeeType.OffsiteAds));         // 15% x 21.60 = 3.24 USD x 1.38 = 4.4712 -> 4.47

        Assert.Equal(9.00m, result.TotalFeesCad);                     // 1.94+1.14+0.15+0.55+0.75+4.47
        Assert.Equal(20.81m, result.ProfitCad);                       // 29.81 - 9.00
        Assert.Equal(69.81m, result.MarginPercent);                   // 20.81 / 29.81 = 69.808...%
        Assert.Equal(1.38m, result.RateToCad);
    }

    [Fact]
    public void OffsiteAdsFee_IsCappedAt100Usd()
    {
        // A CA$2,000 order from an ad: 15% would be CA$300, but the cap is 100 USD x 1.38 = CA$138.00.
        var input = CadWatchOrder() with { ItemsSubtotal = 2000m, ShippingCharged = 0m, SalesTax = 0m, IsOffsiteAdsSale = true };

        var result = FeeCalculator.Calculate(input);

        Assert.Equal(138.00m, Fee(result, FeeType.OffsiteAds));
    }

    [Fact]
    public void OffsiteAdsFee_BelowTheCap_IsNotCapped()
    {
        // CA$500 from an ad: 15% x 500 = 75.00, below the CA$138 cap.
        var input = CadWatchOrder() with { ItemsSubtotal = 500m, ShippingCharged = 0m, SalesTax = 0m, IsOffsiteAdsSale = true };

        var result = FeeCalculator.Calculate(input);

        Assert.Equal(75.00m, Fee(result, FeeType.OffsiteAds));
    }

    [Fact]
    public void TaxOnFees_IsChargedOnTheTotalOfAllOtherFees()
    {
        // Same watch order, but you pay 5% GST on Etsy's fees: 5% x 10.79 = 0.5395 -> 0.54
        var input = CadWatchOrder(Etsy2026 with { TaxOnFeesRate = 0.05m });

        var result = FeeCalculator.Calculate(input);

        Assert.Equal(0.54m, Fee(result, FeeType.TaxOnFees));
        Assert.Equal(11.33m, result.TotalFeesCad);   // 10.79 + 0.54
        Assert.Equal(63.57m, result.ProfitCad);      // 64.11 - 0.54
    }

    [Fact]
    public void CheapItemWithExpensivePostage_ShowsALoss()
    {
        // CA$5 item, CA$2 materials, CA$9 postage, no shipping charged to the buyer.
        var input = CadWatchOrder() with { ItemsSubtotal = 5m, ShippingCharged = 0m, SalesTax = 0m, MaterialCostCad = 2m, ShippingLabelCostCad = 9m };

        var result = FeeCalculator.Calculate(input);

        // Fees: transaction 0.325 -> 0.33, processing 0.15 + 0.25 = 0.40, regulatory 0.025 -> 0.03, listing 0.28 => 1.04
        Assert.Equal(1.04m, result.TotalFeesCad);
        Assert.Equal(-7.04m, result.ProfitCad);       // 5 - 1.04 - 2 - 9
        Assert.Equal(-140.80m, result.MarginPercent); // -7.04 / 5
    }

    [Fact]
    public void ZeroRevenue_HasNoMargin_InsteadOfDividingByZero()
    {
        var input = CadWatchOrder() with { ItemsSubtotal = 0m, ShippingCharged = 0m, SalesTax = 0m };

        var result = FeeCalculator.Calculate(input);

        Assert.Null(result.MarginPercent);
    }

    [Fact]
    public void EveryFee_ExplainsHowItWasCalculated()
    {
        var result = FeeCalculator.Calculate(CadWatchOrder());

        Assert.All(result.Fees, f => Assert.False(string.IsNullOrWhiteSpace(f.Explanation)));
    }

    [Fact]
    public void FeeLinesWithZeroAmount_AreLeftOut()
    {
        var result = FeeCalculator.Calculate(CadWatchOrder());

        Assert.DoesNotContain(result.Fees, f => f.Type is FeeType.OffsiteAds or FeeType.CurrencyConversion or FeeType.TaxOnFees);
    }

    [Fact]
    public void InvalidRates_AreRejected()
    {
        var input = CadWatchOrder(Etsy2026 with { TransactionFeeRate = 6.5m }); // someone typed 6.5 instead of 0.065

        var error = Assert.Throws<ArgumentException>(() => FeeCalculator.Calculate(input));
        Assert.Contains("TransactionFeeRate", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-1, 1)]       // negative quantity
    [InlineData(1, 0)]        // missing exchange rate
    public void ImpossibleInput_IsRejected(int quantity, int rateToCad)
    {
        var input = CadWatchOrder() with { TotalQuantity = quantity, RateToCad = rateToCad };

        Assert.Throws<ArgumentException>(() => FeeCalculator.Calculate(input));
    }
}
