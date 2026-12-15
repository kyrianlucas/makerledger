using MakerLedger.Core.Fees;

namespace MakerLedger.Core.Tests.Fees;

public class FeeRatesTests
{
    private static readonly FeeRates Valid = new()
    {
        ListingFeeUsd = 0.20m,
        TransactionFeeRate = 0.065m,
        ProcessingFeeRate = 0.03m,
        ProcessingFeeFixedCad = 0.25m,
        RegulatoryFeeRate = 0.005m,
        OffsiteAdsFeeRate = 0.15m,
        OffsiteAdsFeeCapUsd = 100m,
        CurrencyConversionFeeRate = 0.025m,
    };

    [Fact]
    public void RealisticRates_AreValid() => Assert.Empty(Valid.Validate());

    [Fact]
    public void PercentTypedAsWholeNumber_IsReported()
    {
        var problems = (Valid with { OffsiteAdsFeeRate = 15m }).Validate();

        Assert.Contains(problems, p => p.Contains("OffsiteAdsFeeRate", StringComparison.Ordinal));
    }

    [Fact]
    public void NegativeAmounts_AreReported()
    {
        var problems = (Valid with { ListingFeeUsd = -0.20m, ProcessingFeeFixedCad = -1m }).Validate();

        Assert.Equal(2, problems.Count);
    }
}
