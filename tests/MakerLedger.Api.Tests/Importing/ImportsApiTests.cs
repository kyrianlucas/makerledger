using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using MakerLedger.Api.Importing;
using MakerLedger.Api.Shops;
using MakerLedger.Api.Tests.Infrastructure;
using MakerLedger.Core.Entities;
using MakerLedger.Infrastructure.Importing;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Api.Tests.Importing;

/// <summary>Uploads through real HTTP into real SQL Server, so the database's unique indexes are part of the test.</summary>
[Collection(SqlServerTestGroup.Name)]
public class ImportsApiTests(SqlServerApiFactory factory)
{
    private const string TwoOrders = """
        Sale Date,Order ID,Item Name,Quantity,Price,Currency,Transaction ID,SKU,Order Shipping,Order Sales Tax,Discount Amount
        12/01/26,9001,"Jade watch, classic",1,89.00,CAD,1,JBW-CLASSIC,12.00,5.05,0.00
        12/02/26,9002,Jade watch petite,1,79.00,CAD,2,JBW-PETITE,12.00,4.55,0.00
        12/02/26,9002,"Jade watch, classic",1,89.00,CAD,3,JBW-CLASSIC,12.00,4.55,0.00
        """;

    private static async Task<int> CreateShopAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/shops", new { name = $"Shop {Guid.NewGuid():N}", currencyCode = "CAD" });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ShopDto>())!.Id;
    }

    private static Task<HttpResponseMessage> UploadAsync(HttpClient client, int shopId, string csv, string fileName = "EtsySoldOrderItems2026-12.csv")
    {
        var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "file", fileName);
        return client.PostAsync($"/api/shops/{shopId}/imports", content);
    }

    [Fact]
    public async Task Upload_AddsOrders_AndReportsWhatHappened()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shopId = await CreateShopAsync(client);

        var response = await UploadAsync(client, shopId, TwoOrders);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var report = (await response.Content.ReadFromJsonAsync<ImportReport>())!;
        Assert.Equal((2, 3, 0), (report.OrdersAdded, report.ItemsAdded, report.OrdersSkippedAsDuplicates));
        Assert.Equal(2, report.UnmatchedItems.Count); // the new shop has no products yet

        await factory.WithDbAsync(async db =>
        {
            var order = await db.Orders.Include(o => o.Items).SingleAsync(o => o.ShopId == shopId && o.EtsyOrderId == "9002");
            Assert.Equal(168.00m, order.ItemsTotal);
            Assert.Equal(12.00m, order.ShippingCharged); // once, not once per row
            Assert.Equal(184.55m, order.OrderTotal);
        });
    }

    [Fact]
    public async Task UploadingTheSameFileAgain_AddsNothing_AndSaysSo()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shopId = await CreateShopAsync(client);
        await UploadAsync(client, shopId, TwoOrders);

        var report = (await (await UploadAsync(client, shopId, TwoOrders)).Content.ReadFromJsonAsync<ImportReport>())!;

        Assert.Equal((0, 2), (report.OrdersAdded, report.OrdersSkippedAsDuplicates));
        Assert.NotNull(report.SameFileAlreadyImportedAt);
        await factory.WithDbAsync(async db => Assert.Equal(2, await db.Orders.CountAsync(o => o.ShopId == shopId)));
    }

    [Fact]
    public async Task Upload_MatchesItemsToTheShopsProducts()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shopId = await CreateShopAsync(client);
        await factory.WithDbAsync(async db =>
        {
            db.Products.Add(new Product { ShopId = shopId, Name = "Classic", Sku = "JBW-CLASSIC", Kind = ProductKind.Physical, StockQuantity = 3 });
            await db.SaveChangesAsync();
        });

        var report = (await (await UploadAsync(client, shopId, TwoOrders)).Content.ReadFromJsonAsync<ImportReport>())!;

        var unmatched = Assert.Single(report.UnmatchedItems);
        Assert.Equal("JBW-PETITE", unmatched.Sku);
    }

    [Fact]
    public async Task History_ListsImportsNewestFirst()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shopId = await CreateShopAsync(client);
        await UploadAsync(client, shopId, TwoOrders, "first.csv");
        await UploadAsync(client, shopId, TwoOrders, "second.csv");

        var history = (await client.GetFromJsonAsync<List<ImportBatchDto>>($"/api/shops/{shopId}/imports"))!;

        Assert.Equal(["second.csv", "first.csv"], history.Select(h => h.FileName));
        Assert.Equal(2, history[0].OrdersSkippedAsDuplicates);
    }

    [Fact]
    public async Task SomeoneElsesShop_Is404_ForUploadAndHistory()
    {
        using var alice = await TestUsers.LoggedInClientAsync(factory);
        using var bob = await TestUsers.LoggedInClientAsync(factory);
        var aliceShop = await CreateShopAsync(alice);

        Assert.Equal(HttpStatusCode.NotFound, (await UploadAsync(bob, aliceShop, TwoOrders)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/shops/{aliceShop}/imports")).StatusCode);
        await factory.WithDbAsync(async db => Assert.Equal(0, await db.Orders.CountAsync(o => o.ShopId == aliceShop)));
    }

    [Fact]
    public async Task NotLoggedIn_Is401()
    {
        using var anonymous = factory.CreateBrowserLikeClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await UploadAsync(anonymous, 1, TwoOrders)).StatusCode);
    }

    [Theory]
    [InlineData("orders.xlsx", "Sale Date\n")]
    [InlineData("orders.csv", "")]
    public async Task WrongOrEmptyFile_Is400(string fileName, string content)
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shopId = await CreateShopAsync(client);

        Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(client, shopId, content, fileName)).StatusCode);
    }

    [Fact]
    public async Task TooLargeFile_Is400()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shopId = await CreateShopAsync(client);
        var big = new string('x', (int)ImportsController.MaxFileBytes + 1);

        var response = await UploadAsync(client, shopId, big);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
