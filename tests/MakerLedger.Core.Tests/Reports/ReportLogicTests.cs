using MakerLedger.Core.Fees;
using MakerLedger.Core.Reports;

namespace MakerLedger.Core.Tests.Reports;

public class ProfitAllocatorTests
{
    private static ProfitBreakdown Order(decimal revenue, decimal fees, decimal materials, decimal postage) =>
        new(revenue, [], fees, materials, postage, revenue - fees - materials - postage, null, 1m);

    [Fact]
    public void TwoItems_ShareFeesAndPostageByPrice_ButKeepTheirOwnMaterials()
    {
        // CA$89 Classic + CA$79 Petite, $12 shipping: revenue 180, fees 20, postage 10, materials 16.60 + 12.00.
        var order = Order(revenue: 180.00m, fees: 20.00m, materials: 28.60m, postage: 10.00m);

        var lines = ProfitAllocator.Allocate(order, [
            new AllocationLine("classic", 1, 89m, 16.60m),
            new AllocationLine("petite", 1, 79m, 12.00m),
        ]);

        // Classic's share is 89/168 = 0.5297...:
        //   revenue 180 x 0.5297 = 95.357 -> 95.36, fees 20 x 0.5297 = 10.595 -> 10.60, postage 10 x 0.5297 = 5.298 -> 5.30
        //   profit 95.36 - 10.60 - 16.60 - 5.30 = 62.86
        // Petite gets the rest: revenue 84.64, fees 9.40, postage 4.70; profit 84.64 - 9.40 - 12.00 - 4.70 = 58.54
        Assert.Equal((95.36m, 10.60m, 16.60m, 5.30m, 62.86m), (lines[0].RevenueCad, lines[0].FeesCad, lines[0].MaterialsCad, lines[0].PostageCad, lines[0].ProfitCad));
        Assert.Equal((84.64m, 9.40m, 12.00m, 4.70m, 58.54m), (lines[1].RevenueCad, lines[1].FeesCad, lines[1].MaterialsCad, lines[1].PostageCad, lines[1].ProfitCad));
        Assert.Equal(order.ProfitCad, lines.Sum(l => l.ProfitCad)); // 121.40: nothing lost or invented
    }

    [Fact]
    public void Pennies_NeverAppearOrDisappear()
    {
        // $10.00 split three ways is 3.333...: rounded 3.33 + 3.33, and the last item gets the leftover 3.34.
        var lines = ProfitAllocator.Allocate(Order(10.00m, 0, 0, 0), [
            new AllocationLine("a", 1, 5m, 0), new AllocationLine("b", 1, 5m, 0), new AllocationLine("c", 1, 5m, 0),
        ]);

        Assert.Equal([3.33m, 3.33m, 3.34m], lines.Select(l => l.RevenueCad));
    }

    [Fact]
    public void FreeItems_AreSplitByQuantityInstead()
    {
        // 100% coupon: only $12 shipping was paid. Items 1 and 3 units: shares 1/4 and 3/4.
        var lines = ProfitAllocator.Allocate(Order(12.00m, 1.00m, 0, 0), [
            new AllocationLine("a", 1, 0m, 0), new AllocationLine("b", 3, 0m, 0),
        ]);

        Assert.Equal([(3.00m, 0.25m), (9.00m, 0.75m)], lines.Select(l => (l.RevenueCad, l.FeesCad)));
    }

    [Fact]
    public void SingleItem_GetsTheWholeOrder()
    {
        // The hand-worked CA$89 watch from FeeCalculatorTests: revenue 101.00, fees 10.79, materials 16.60, postage 9.50.
        var line = Assert.Single(ProfitAllocator.Allocate(Order(101.00m, 10.79m, 16.60m, 9.50m), [new AllocationLine("classic", 1, 89m, 16.60m)]));

        Assert.Equal(64.11m, line.ProfitCad);
    }
}

public class ReportPeriodsTests
{
    private static DateOnly D(int month, int day) => new(2026, month, day);

    [Theory]
    [InlineData(12, 17, 12, 14)] // Thursday -> Monday 14 Dec
    [InlineData(12, 20, 12, 14)] // Sunday belongs to the week that started on Monday
    [InlineData(12, 14, 12, 14)] // Monday is its own week start
    [InlineData(12, 1, 11, 30)]  // Tue 1 Dec is in the week that started Mon 30 Nov
    public void Week_StartsOnMonday(int month, int day, int startMonth, int startDay) =>
        Assert.Equal(D(startMonth, startDay), ReportPeriods.StartOf(D(month, day), ReportGrouping.Week));

    [Fact]
    public void Month_StartsOnTheFirst() =>
        Assert.Equal(D(12, 1), ReportPeriods.StartOf(D(12, 17), ReportGrouping.Month));

    [Fact]
    public void Between_IncludesEveryBucket_EvenEmptyOnes()
    {
        Assert.Equal([D(11, 30), D(12, 7), D(12, 14)], ReportPeriods.Between(D(12, 1), D(12, 15), ReportGrouping.Week));
        Assert.Equal([D(7, 1), D(8, 1), D(9, 1), D(10, 1), D(11, 1), D(12, 1)], ReportPeriods.Between(D(7, 15), D(12, 1), ReportGrouping.Month));
        Assert.Equal(3, ReportPeriods.Between(D(12, 30), new DateOnly(2027, 1, 1), ReportGrouping.Day).Count()); // across New Year
    }
}

public class ProfitTotalsTests
{
    [Fact]
    public void Margin_IsNullWithNoRevenue_AndRoundedOtherwise()
    {
        Assert.Null(ProfitTotals.Margin(5m, 0m));
        Assert.Equal(63.48m, ProfitTotals.Margin(64.11m, 101.00m)); // 63.4752... -> 63.48
    }
}
