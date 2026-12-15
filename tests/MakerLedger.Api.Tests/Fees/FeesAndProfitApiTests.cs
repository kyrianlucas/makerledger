using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MakerLedger.Api.Fees;
using MakerLedger.Api.Shops;
using MakerLedger.Api.Tests.Infrastructure;
using MakerLedger.Core.Entities;
using MakerLedger.Core.Fees;

namespace MakerLedger.Api.Tests.Fees;

/// <summary>
/// End-to-end: real HTTP, real SQL Server, fixed exchange rate (1 USD = 1.38 CAD), default fee rates from appsettings.json.
/// The headline numbers match FeeCalculatorTests' hand-worked CA$89 watch example.
/// </summary>
[Collection(SqlServerTestGroup.Name)]
public class FeesAndProfitApiTests(SqlServerApiFactory factory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static readonly DateOnly OrderDate = new(2026, 12, 11);

    private static async Task<int> CreateShopAsync(HttpClient client, string currency = "CAD")
    {
        var response = await client.PostAsJsonAsync("/api/shops", new { name = $"Shop {Guid.NewGuid():N}", currencyCode = currency });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ShopDto>())!.Id;
    }

    /// <summary>Adds the Classic jade watch (materials cost 16.60 per watch) straight into the database.</summary>
    private async Task<int> AddClassicWatchAsync(int shopId)
    {
        var productId = 0;
        await factory.WithDbAsync(async db =>
        {
            Material M(string name, decimal cost) => new() { ShopId = shopId, Name = name, Unit = "piece", UnitCostCad = cost, StockQuantity = 100 };
            var watch = new Product { ShopId = shopId, Name = "Classic", Kind = ProductKind.Physical, StockQuantity = 5 };
            watch.Materials.AddRange([
                new ProductMaterial { Material = M("Bead", 0.375m), QuantityPerUnit = 18 },
                new ProductMaterial { Material = M("Face", 6.80m), QuantityPerUnit = 1 },
                new ProductMaterial { Material = M("Clasp", 1.15m), QuantityPerUnit = 1 },
                new ProductMaterial { Material = M("Box", 1.90m), QuantityPerUnit = 1 },
            ]);
            db.Products.Add(watch);
            await db.SaveChangesAsync();
            productId = watch.Id;
        });
        return productId;
    }

    private static object WatchPreview(int productId) => new
    {
        lines = new[] { new { productId, quantity = 1, unitPrice = 89.00m } },
        orderDate = OrderDate,
        shippingCharged = 12.00m,
        salesTax = 5.05m,
        shippingLabelCostCad = 9.50m,
    };

    [Fact]
    public async Task Preview_WatchOrder_MatchesTheHandCalculation()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shopId = await CreateShopAsync(client);
        var productId = await AddClassicWatchAsync(shopId);

        var response = await client.PostAsJsonAsync($"/api/shops/{shopId}/profit/preview", WatchPreview(productId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = (await response.Content.ReadFromJsonAsync<ProfitBreakdown>(Json))!;
        Assert.Equal(101.00m, result.RevenueCad);
        Assert.Equal(10.79m, result.TotalFeesCad);
        Assert.Equal(16.60m, result.MaterialCostCad); // read from the product's recipe in the database
        Assert.Equal(64.11m, result.ProfitCad);
        Assert.Equal(63.48m, result.MarginPercent);
    }

    [Fact]
    public async Task Preview_UsdDigitalSale_ConvertsToCad()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shopId = await CreateShopAsync(client, "USD");

        var response = await client.PostAsJsonAsync($"/api/shops/{shopId}/profit/preview", new
        {
            lines = new[] { new { productId = (int?)null, quantity = 2, unitPrice = 12.00m } },
            orderDate = OrderDate,
            discountAmount = 2.40m,
            isOffsiteAdsSale = true,
        });

        var result = (await response.Content.ReadFromJsonAsync<ProfitBreakdown>(Json))!;
        Assert.Equal(29.81m, result.RevenueCad); // shop currency USD is used when the request doesn't give one
        Assert.Equal(9.00m, result.TotalFeesCad);
        Assert.Equal(20.81m, result.ProfitCad);
        Assert.Contains(result.Fees, f => f.Type == FeeType.CurrencyConversion);
    }

    [Fact]
    public async Task Preview_ProductFromAnotherShop_Returns400()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shopA = await CreateShopAsync(client);
        var shopB = await CreateShopAsync(client);
        var productInB = await AddClassicWatchAsync(shopB);

        var response = await client.PostAsJsonAsync($"/api/shops/{shopA}/profit/preview", WatchPreview(productInB));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Preview_SomeoneElsesShop_Returns404()
    {
        using var alice = await TestUsers.LoggedInClientAsync(factory);
        using var bob = await TestUsers.LoggedInClientAsync(factory);
        var aliceShop = await CreateShopAsync(alice);

        var response = await bob.PostAsJsonAsync($"/api/shops/{aliceShop}/profit/preview", WatchPreview(productId: 0));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task OrderProfit_ForAnImportedOrder_UsesTheOrderDetails()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shopId = await CreateShopAsync(client);
        var productId = await AddClassicWatchAsync(shopId);
        var orderId = 0;
        await factory.WithDbAsync(async db =>
        {
            var order = new Order
            {
                ShopId = shopId, EtsyOrderId = "3141592653", OrderDate = OrderDate, CurrencyCode = "CAD",
                ItemsTotal = 89m, ShippingCharged = 12m, SalesTax = 5.05m, OrderTotal = 106.05m, ShippingLabelCostCad = 9.50m,
            };
            order.Items.Add(new OrderItem { EtsyTransactionId = "1", ProductId = productId, ItemName = "Classic", Quantity = 1, UnitPrice = 89m });
            db.Orders.Add(order);
            await db.SaveChangesAsync();
            orderId = order.Id;
        });

        var result = (await client.GetFromJsonAsync<ProfitBreakdown>($"/api/shops/{shopId}/orders/{orderId}/profit", Json))!;

        Assert.Equal(64.11m, result.ProfitCad);
    }

    [Fact]
    public async Task FeeSchedule_AppliesFromItsStartDate_AndOlderOrdersKeepOldRates()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shopId = await CreateShopAsync(client);
        var defaults = (await client.GetFromJsonAsync<FeeRates>("/api/fee-defaults"))!;

        // Pretend Etsy raises the transaction fee to 7% on 1 Feb 2027.
        var create = await client.PostAsJsonAsync($"/api/shops/{shopId}/fee-schedules", new
        {
            effectiveFrom = new DateOnly(2027, 2, 1),
            rates = defaults with { TransactionFeeRate = 0.07m },
            note = "Etsy fee increase",
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var before = (await client.GetFromJsonAsync<FeeRates>($"/api/shops/{shopId}/fee-schedules/effective?date=2027-01-31"))!;
        var after = (await client.GetFromJsonAsync<FeeRates>($"/api/shops/{shopId}/fee-schedules/effective?date=2027-02-01"))!;

        Assert.Equal(0.065m, before.TransactionFeeRate);
        Assert.Equal(0.07m, after.TransactionFeeRate);
    }

    [Fact]
    public async Task FeeSchedule_PercentTypedAsWholeNumber_Returns400()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shopId = await CreateShopAsync(client);
        var defaults = (await client.GetFromJsonAsync<FeeRates>("/api/fee-defaults"))!;

        var response = await client.PostAsJsonAsync($"/api/shops/{shopId}/fee-schedules", new
        {
            effectiveFrom = new DateOnly(2027, 1, 1),
            rates = defaults with { TransactionFeeRate = 6.5m },
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task FeeSchedule_SameStartDateTwice_Returns409()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shopId = await CreateShopAsync(client);
        var defaults = (await client.GetFromJsonAsync<FeeRates>("/api/fee-defaults"))!;
        var body = new { effectiveFrom = new DateOnly(2027, 1, 1), rates = defaults };

        await client.PostAsJsonAsync($"/api/shops/{shopId}/fee-schedules", body);
        var again = await client.PostAsJsonAsync($"/api/shops/{shopId}/fee-schedules", body);

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task FeeSchedules_OfSomeoneElsesShop_AreHidden()
    {
        using var alice = await TestUsers.LoggedInClientAsync(factory);
        using var bob = await TestUsers.LoggedInClientAsync(factory);
        var aliceShop = await CreateShopAsync(alice);

        var response = await bob.GetAsync(new Uri($"/api/shops/{aliceShop}/fee-schedules", UriKind.Relative));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
