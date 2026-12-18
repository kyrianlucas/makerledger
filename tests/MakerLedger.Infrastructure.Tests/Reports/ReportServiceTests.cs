using MakerLedger.Core.Entities;
using MakerLedger.Core.Fees;
using MakerLedger.Core.Reports;
using MakerLedger.Infrastructure.Importing;
using MakerLedger.Infrastructure.Inventory;
using MakerLedger.Infrastructure.Persistence;
using MakerLedger.Infrastructure.Profit;
using MakerLedger.Infrastructure.Reports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MakerLedger.Infrastructure.Tests.Reports;

/// <summary>
/// The expected numbers were NOT produced by this code. They were worked out separately in PowerShell straight
/// from the jade sample CSV, using the fee formula with the default rates (1 USD = 1.38 CAD, Classic materials 16.60,
/// Petite 14.07, JBW-ROSE has no product so no materials):
///   whole year : 48 orders, 55 units, revenue 5298.50, fees 573.97, materials 815.13, profit 3909.40, margin 73.78%
///   December   : 11 orders, revenue 1388.00, fees 150.64, profit 1045.75 (fees 199.18 if the transaction fee were 10%)
///   July       :  3 orders, revenue  364.10, fees  38.94, profit  263.82
/// </summary>
public class ReportServiceTests
{
    private static readonly DateOnly Jan1 = new(2026, 1, 1);
    private static readonly DateOnly Dec31 = new(2026, 12, 31);

    private static readonly FeeRates Defaults = new()
    {
        ListingFeeUsd = 0.20m, TransactionFeeRate = 0.065m, ProcessingFeeRate = 0.03m, ProcessingFeeFixedCad = 0.25m,
        RegulatoryFeeRate = 0.005m, OffsiteAdsFeeRate = 0.15m, OffsiteAdsFeeCapUsd = 100m, CurrencyConversionFeeRate = 0.025m, TaxOnFeesRate = 0m,
    };

    /// <summary>1 USD = 1.38 CAD every day, unless told to have no USD rates at all (to simulate the bank being down).</summary>
    private sealed class TestRates(bool usdAvailable = true) : IExchangeRateProvider
    {
        private decimal? Rate(string currency) => currency.ToUpperInvariant() switch
        {
            "CAD" => 1m,
            "USD" when usdAvailable => 1.38m,
            _ => null,
        };

        public Task<decimal> GetRateToCadAsync(string currencyCode, DateOnly onDate, CancellationToken cancellationToken = default) =>
            Task.FromResult(Rate(currencyCode) ?? throw new ExchangeRateUnavailableException("none"));

        public Task<IReadOnlyDictionary<DateOnly, decimal>> GetDailyRatesToCadAsync(string currencyCode, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default)
        {
            var rate = Rate(currencyCode);
            IReadOnlyDictionary<DateOnly, decimal> days = rate is null ? new Dictionary<DateOnly, decimal>()
                : Enumerable.Range(0, toDate.DayNumber - fromDate.DayNumber + 1).ToDictionary(i => fromDate.AddDays(i), _ => rate.Value);
            return Task.FromResult(days);
        }
    }

    private sealed record Demo(MakerLedgerDbContext Db, ReportService Reports, int JadeId, int PrintsId);

    private static async Task<Demo> CreateDemoWithSamplesAsync(IExchangeRateProvider? rates = null)
    {
        var db = new MakerLedgerDbContext(new DbContextOptionsBuilder<MakerLedgerDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await DevDataSeeder.SeedAsync(db, "user-1");
        var jade = await db.Shops.Where(s => s.CurrencyCode == "CAD").Select(s => s.Id).SingleAsync();
        var prints = await db.Shops.Where(s => s.CurrencyCode == "USD").Select(s => s.Id).SingleAsync();

        foreach (var (shopId, file) in new[] { (jade, "demo-jade-and-hour_order-items_2026.csv"), (prints, "demo-pixel-meadow-prints_order-items_2026.csv") })
        {
            await using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "samples", file));
            await new OrderImporter(db, new InventoryService(db)).ImportAsync(shopId, new EtsyCsvOrderSource(stream), file);
        }

        db.ChangeTracker.Clear();
        return new Demo(db, new ReportService(db, rates ?? new TestRates(), Options.Create(Defaults)), jade, prints);
    }

    [Fact]
    public async Task Summary_MatchesTheIndependentCalculation()
    {
        var demo = await CreateDemoWithSamplesAsync();

        var report = await demo.Reports.GetSummaryAsync([demo.JadeId], Jan1, Dec31);

        Assert.Equal(
            ProfitTotals.Sum(48, 55, 5298.50m, 573.97m, 815.13m, 0m),
            report.Totals);
        Assert.Equal(3909.40m, report.Totals.ProfitCad);
        Assert.Equal(73.78m, report.Totals.MarginPercent);
        Assert.Equal(573.97m, report.FeesByType.Values.Sum());
        Assert.Empty(report.Scope.Warnings);
    }

    [Fact]
    public async Task Summary_AgreesWithTheSingleOrderProfitEndpoint()
    {
        // The report values orders in bulk; ProfitService values them one by one. They must agree to the cent.
        var demo = await CreateDemoWithSamplesAsync();
        var profit = new ProfitService(demo.Db, new TestRates(), Options.Create(Defaults));
        var orderIds = await demo.Db.Orders.Where(o => o.ShopId == demo.PrintsId).Select(o => o.Id).ToListAsync();

        var oneByOne = 0m;
        foreach (var id in orderIds)
        {
            oneByOne += (await profit.CalculateForOrderAsync(id)).ProfitCad;
        }

        var report = await demo.Reports.GetSummaryAsync([demo.PrintsId], Jan1, Dec31);
        Assert.Equal(oneByOne, report.Totals.ProfitCad);
        Assert.Equal(96, report.Totals.Orders);
    }

    [Fact]
    public async Task Monthly_ShowsEachMonth_AndAddsUpToTheSummary()
    {
        var demo = await CreateDemoWithSamplesAsync();

        var report = await demo.Reports.GetProfitOverTimeAsync([demo.JadeId], new DateOnly(2026, 7, 1), Dec31, ReportGrouping.Month);

        Assert.Equal(6, report.Points.Count);
        var july = report.Points[0].Totals;
        var december = report.Points[5].Totals;
        Assert.Equal((3, 364.10m, 38.94m, 263.82m), (july.Orders, july.RevenueCad, july.FeesCad, july.ProfitCad));
        Assert.Equal((11, 1388.00m, 150.64m, 1045.75m), (december.Orders, december.RevenueCad, december.FeesCad, december.ProfitCad));
        Assert.Equal(3909.40m, report.Points.Sum(p => p.Totals.ProfitCad));
    }

    [Fact]
    public async Task Weekly_IncludesEmptyWeeksAsZero()
    {
        var demo = await CreateDemoWithSamplesAsync();

        var report = await demo.Reports.GetProfitOverTimeAsync([demo.JadeId], new DateOnly(2026, 7, 1), Dec31, ReportGrouping.Week);

        // Weeks starting Mon 29 Jun ... Mon 28 Dec = 27 buckets; 48 orders spread over them.
        Assert.Equal(27, report.Points.Count);
        Assert.Equal(new DateOnly(2026, 6, 29), report.Points[0].PeriodStart);
        Assert.Equal(48, report.Points.Sum(p => p.Totals.Orders));
        Assert.Contains(report.Points, p => p.Totals == ProfitTotals.Zero);
    }

    [Fact]
    public async Task FeeSchedule_AppliesOnlyFromItsDate()
    {
        var demo = await CreateDemoWithSamplesAsync();
        var schedule = new FeeSchedule { ShopId = demo.JadeId, EffectiveFrom = new DateOnly(2026, 12, 1), Note = "Test: 10% transaction fee" };
        schedule.SetRates(Defaults with { TransactionFeeRate = 0.10m });
        demo.Db.FeeSchedules.Add(schedule);
        await demo.Db.SaveChangesAsync();

        var report = await demo.Reports.GetProfitOverTimeAsync([demo.JadeId], new DateOnly(2026, 7, 1), Dec31, ReportGrouping.Month);

        Assert.Equal(38.94m, report.Points[0].Totals.FeesCad);  // July: old rates
        Assert.Equal(199.18m, report.Points[5].Totals.FeesCad); // December: 10% transaction fee
    }

    [Fact]
    public async Task Products_SplitTheOrders_AndStillAddUp()
    {
        var demo = await CreateDemoWithSamplesAsync();

        var report = await demo.Reports.GetProductMarginsAsync([demo.JadeId], Jan1, Dec31);

        var classic = report.Products.Single(p => p.Sku == "JBW-CLASSIC");
        var petite = report.Products.Single(p => p.Sku == "JBW-PETITE");
        var rose = report.Products.Single(p => p.Sku == "JBW-ROSE");
        Assert.Equal((33, 547.80m), (classic.Totals.UnitsSold, classic.Totals.MaterialsCad)); // 33 x 16.60
        Assert.Equal((19, 267.33m), (petite.Totals.UnitsSold, petite.Totals.MaterialsCad));   // 19 x 14.07
        Assert.Equal((3, 0m), (rose.Totals.UnitsSold, rose.Totals.MaterialsCad));
        Assert.Null(rose.ProductId); // sold, but not set up as a product: still shown, by SKU

        Assert.Equal(5298.50m, report.Products.Sum(p => p.Totals.RevenueCad));
        Assert.Equal(3909.40m, report.Products.Sum(p => p.Totals.ProfitCad));
    }

    [Fact]
    public async Task Products_AreRankedByMargin_BestAndWorst()
    {
        var demo = await CreateDemoWithSamplesAsync();

        var report = await demo.Reports.GetProductMarginsAsync([demo.JadeId, demo.PrintsId], Jan1, Dec31);

        var margins = report.Products.Select(p => p.Totals.MarginPercent!.Value).ToList();
        Assert.Equal(margins.OrderDescending(), margins);

        // Best/worst only rank real products. The two shops have 5 (Classic, Petite and 3 prints).
        var real = report.Products.Where(p => p.ProductId is not null).ToList();
        Assert.Equal(5, report.Best.Count);
        Assert.Equal(real, report.Best);
        Assert.Equal(real.AsEnumerable().Reverse(), report.Worst);
    }

    [Fact]
    public async Task UnmatchedItems_AreListed_ButNeverCalledBestOrWorst()
    {
        // JBW-ROSE and DP-CUSTOM have no product, so no material cost: their margin is flattering, not real.
        var demo = await CreateDemoWithSamplesAsync();

        var report = await demo.Reports.GetProductMarginsAsync([demo.JadeId, demo.PrintsId], Jan1, Dec31);

        Assert.Equal(["DP-CUSTOM", "JBW-ROSE"], report.Products.Where(p => p.ProductId is null).Select(p => p.Sku).Order());
        Assert.DoesNotContain(report.Best.Concat(report.Worst), p => p.ProductId is null);
    }

    [Fact]
    public async Task TwoShops_CombineInCad()
    {
        var demo = await CreateDemoWithSamplesAsync();

        var jade = await demo.Reports.GetSummaryAsync([demo.JadeId], Jan1, Dec31);
        var prints = await demo.Reports.GetSummaryAsync([demo.PrintsId], Jan1, Dec31);
        var both = await demo.Reports.GetSummaryAsync([demo.JadeId, demo.PrintsId], Jan1, Dec31);

        Assert.Equal(jade.Totals.ProfitCad + prints.Totals.ProfitCad, both.Totals.ProfitCad);
        Assert.Equal(48 + 96, both.Totals.Orders);
        Assert.True(both.FeesByType.ContainsKey(FeeType.CurrencyConversion)); // the USD shop pays conversion
        Assert.False(jade.FeesByType.ContainsKey(FeeType.CurrencyConversion));
    }

    [Fact]
    public async Task MissingExchangeRates_LeaveOrdersOut_WithAWarning_InsteadOfFailing()
    {
        var demo = await CreateDemoWithSamplesAsync(new TestRates(usdAvailable: false));

        var report = await demo.Reports.GetSummaryAsync([demo.JadeId], Jan1, Dec31);

        // Even CAD orders need USD: Etsy's listing fee is charged in USD.
        Assert.Equal(48, report.Scope.OrdersMissingExchangeRate);
        Assert.Equal(ProfitTotals.Zero, report.Totals);
        Assert.Single(report.Scope.Warnings);
    }

    [Fact]
    public async Task NoOrders_GivesZeros_NotAnError()
    {
        var demo = await CreateDemoWithSamplesAsync();

        var report = await demo.Reports.GetSummaryAsync([demo.JadeId], new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31));

        Assert.Equal(ProfitTotals.Zero, report.Totals);
    }

    [Fact]
    public async Task NonsenseRanges_AreRefused()
    {
        var demo = await CreateDemoWithSamplesAsync();

        await Assert.ThrowsAsync<InvalidReportRequestException>(() => demo.Reports.GetSummaryAsync([demo.JadeId], Dec31, Jan1));
        await Assert.ThrowsAsync<InvalidReportRequestException>(() => demo.Reports.GetSummaryAsync([demo.JadeId], new DateOnly(2015, 1, 1), Dec31));
        await Assert.ThrowsAsync<InvalidReportRequestException>(() =>
            demo.Reports.GetProfitOverTimeAsync([demo.JadeId], new DateOnly(2025, 1, 1), Dec31, ReportGrouping.Day));
    }
}
