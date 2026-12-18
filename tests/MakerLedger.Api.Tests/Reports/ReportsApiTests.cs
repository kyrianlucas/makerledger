using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MakerLedger.Api.Shops;
using MakerLedger.Api.Tests.Infrastructure;
using MakerLedger.Core.Reports;

namespace MakerLedger.Api.Tests.Reports;

/// <summary>
/// Reports through real HTTP and SQL Server (1 USD = 1.38 CAD, default fee rates).
/// The CA$89 watch is the hand-worked example from FeeCalculatorTests: revenue 89 + 12 shipping = 101.00,
/// fees 6.57 + 3.43 + 0.51 + 0.28 = 10.79. No product is set up, so no materials: profit 90.21, margin 89.32%.
/// </summary>
[Collection(SqlServerTestGroup.Name)]
public class ReportsApiTests(SqlServerApiFactory factory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private const string Range = "from=2026-12-01&to=2026-12-31";

    private const string OneWatch = """
        Sale Date,Order ID,Item Name,Quantity,Price,Currency,Transaction ID,SKU,Order Shipping,Order Sales Tax
        12/10/26,8001,Jade watch,1,89.00,CAD,1,JBW-CLASSIC,12.00,5.05
        """;

    private const string OnePrint = """
        Sale Date,Order ID,Item Name,Quantity,Price,Currency,Transaction ID,SKU
        12/16/26,8101,Misty print,1,12.00,USD,1,DP-MISTY
        """;

    private static async Task<int> CreateShopWithOrdersAsync(HttpClient client, string currency, string csv)
    {
        var shop = await client.PostAsJsonAsync("/api/shops", new { name = $"Shop {Guid.NewGuid():N}", currencyCode = currency });
        var shopId = (await shop.Content.ReadFromJsonAsync<ShopDto>())!.Id;

        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "file", "orders.csv");
        (await client.PostAsync($"/api/shops/{shopId}/imports", content)).EnsureSuccessStatusCode();
        return shopId;
    }

    private static async Task<T> GetAsync<T>(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    [Fact]
    public async Task Summary_ForOneShop_MatchesTheHandWorkedWatch()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shopId = await CreateShopWithOrdersAsync(client, "CAD", OneWatch);

        var report = await GetAsync<SummaryReport>(client, $"/api/reports/summary?shopId={shopId}&{Range}");

        Assert.Equal((1, 101.00m, 10.79m, 90.21m, 89.32m),
            (report.Totals.Orders, report.Totals.RevenueCad, report.Totals.FeesCad, report.Totals.ProfitCad, report.Totals.MarginPercent));
    }

    [Fact]
    public async Task Summary_WithoutShopId_CombinesAllYourShops()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var cad = await CreateShopWithOrdersAsync(client, "CAD", OneWatch);
        var usd = await CreateShopWithOrdersAsync(client, "USD", OnePrint);

        var watch = await GetAsync<SummaryReport>(client, $"/api/reports/summary?shopId={cad}&{Range}");
        var print = await GetAsync<SummaryReport>(client, $"/api/reports/summary?shopId={usd}&{Range}");
        var both = await GetAsync<SummaryReport>(client, $"/api/reports/summary?{Range}");

        Assert.Equal(2, both.Totals.Orders);
        Assert.Equal(watch.Totals.ProfitCad + print.Totals.ProfitCad, both.Totals.ProfitCad);
        Assert.Equal(16.56m, print.Totals.RevenueCad); // US$12 x 1.38
    }

    [Fact]
    public async Task ProfitOverTime_ByWeek_HasEveryWeekOfTheRange()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shopId = await CreateShopWithOrdersAsync(client, "CAD", OneWatch);

        var report = await GetAsync<TimeSeriesReport>(client, $"/api/reports/profit-over-time?shopId={shopId}&{Range}&groupBy=Week");

        // Weeks starting 30 Nov, 7, 14, 21, 28 Dec. The watch sold Thu 10 Dec: week of 7 Dec.
        Assert.Equal([new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 28)],
            report.Points.Select(p => p.PeriodStart));
        Assert.Equal([0, 1, 0, 0, 0], report.Points.Select(p => p.Totals.Orders));
    }

    [Fact]
    public async Task Products_ListsItemsEvenWithoutAProduct()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shopId = await CreateShopWithOrdersAsync(client, "CAD", OneWatch);

        var report = await GetAsync<ProductMarginReport>(client, $"/api/reports/products?shopId={shopId}&{Range}");

        var only = Assert.Single(report.Products);
        Assert.Equal(("JBW-CLASSIC", (int?)null, 89.32m), (only.Sku, only.ProductId, only.Totals.MarginPercent));
    }

    [Fact]
    public async Task SomeoneElsesShop_Is404_AndTheCombinedReportOnlyHasYourShops()
    {
        using var alice = await TestUsers.LoggedInClientAsync(factory);
        using var bob = await TestUsers.LoggedInClientAsync(factory);
        var aliceShop = await CreateShopWithOrdersAsync(alice, "CAD", OneWatch);

        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/reports/summary?shopId={aliceShop}&{Range}")).StatusCode);
        var bobsAll = await GetAsync<SummaryReport>(bob, $"/api/reports/summary?{Range}");
        Assert.Equal(0, bobsAll.Totals.Orders);
    }

    [Theory]
    [InlineData("/api/reports/summary?from=2026-12-31&to=2026-12-01")]          // reversed
    [InlineData("/api/reports/profit-over-time?from=2020-01-01&to=2026-12-31&groupBy=Day")] // too many days
    [InlineData("/api/reports/profit-over-time?groupBy=Fortnight")]           // not a grouping
    [InlineData("/api/reports/summary?from=not-a-date")]
    public async Task BadRequests_Are400(string url)
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task NoDates_MeansTheLast12MonthsUpToToday()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);

        var report = await GetAsync<TimeSeriesReport>(client, "/api/reports/profit-over-time");

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Assert.Equal(today, report.Scope.To);
        Assert.Equal(12, report.Points.Count);
    }

    [Fact]
    public async Task NotLoggedIn_Is401()
    {
        using var anonymous = factory.CreateBrowserLikeClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/reports/summary")).StatusCode);
    }
}
