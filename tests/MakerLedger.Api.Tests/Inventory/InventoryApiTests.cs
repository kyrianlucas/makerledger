using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MakerLedger.Api.Inventory;
using MakerLedger.Api.Shops;
using MakerLedger.Api.Tests.Infrastructure;
using MakerLedger.Core.Entities;
using MakerLedger.Core.Inventory;
using MakerLedger.Infrastructure.Importing;
using MakerLedger.Infrastructure.Inventory;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Api.Tests.Inventory;

/// <summary>Products, materials and stock through real HTTP and real SQL Server.</summary>
[Collection(SqlServerTestGroup.Name)]
public class InventoryApiTests(SqlServerApiFactory factory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>A small watch shop: beads (100, alert at 40) and clasps (5, alert at 3); a "Classic" made ahead with 4 in stock (alert at 2).</summary>
    private sealed record WatchShop(HttpClient Client, int ShopId, int BeadsId, int ClaspId, int ClassicId);

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private async Task<WatchShop> CreateWatchShopAsync(HttpClient? client = null)
    {
        client ??= await TestUsers.LoggedInClientAsync(factory);
        var shop = await ReadAsync<ShopDto>(await client.PostAsJsonAsync("/api/shops", new { name = $"Shop {Guid.NewGuid():N}", currencyCode = "CAD" }));
        var root = $"/api/shops/{shop.Id}";

        var beads = await ReadAsync<MaterialDto>(await client.PostAsJsonAsync($"{root}/materials",
            new { name = "Jade bead", unit = "piece", unitCostCad = 0.375m, stockQuantity = 100m, lowStockThreshold = 40m }));
        var clasp = await ReadAsync<MaterialDto>(await client.PostAsJsonAsync($"{root}/materials",
            new { name = "Clasp", unit = "piece", unitCostCad = 1.15m, stockQuantity = 5m, lowStockThreshold = 3m }));
        var classic = await ReadAsync<ProductDto>(await client.PostAsJsonAsync($"{root}/products", new
        {
            name = "Classic",
            sku = "JBW-CLASSIC",
            kind = "Physical",
            stockQuantity = 4,
            lowStockThreshold = 2,
            materials = new[] { new { materialId = beads.Id, quantityPerUnit = 18m }, new { materialId = clasp.Id, quantityPerUnit = 1m } },
        }, Json));

        return new WatchShop(client, shop.Id, beads.Id, clasp.Id, classic.Id);
    }

    private static Task<HttpResponseMessage> UploadAsync(HttpClient client, int shopId, string csv)
    {
        var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "file", "orders.csv");
        return client.PostAsync($"/api/shops/{shopId}/imports", content);
    }

    private const string ThreeClassicsSold = """
        Sale Date,Order ID,Item Name,Quantity,Price,Currency,Transaction ID,SKU
        12/10/26,7001,Classic,1,89.00,CAD,1,JBW-CLASSIC
        12/11/26,7002,Classic,2,89.00,CAD,2,JBW-CLASSIC
        """;

    [Fact]
    public async Task CreatedProduct_ShowsItsRecipe_CostAndStockMode()
    {
        var shop = await CreateWatchShopAsync();

        var classic = await shop.Client.GetFromJsonAsync<ProductDto>($"/api/shops/{shop.ShopId}/products/{shop.ClassicId}", Json);

        Assert.Equal(("MadeAhead", 4, 2), (classic!.StockMode, classic.StockQuantity, classic.Materials.Count));
        Assert.Equal(7.90m, classic.MaterialCostPerUnitCad); // 18 x 0.375 + 1 x 1.15
        Assert.NotNull(classic.StockCountedOn);              // starting stock counts as a count
    }

    [Fact]
    public async Task ImportingSales_LowersStock_AndReportsTheNewAlert()
    {
        var shop = await CreateWatchShopAsync();
        // Say the 4 watches were counted on 1 Dec, before the sales on 10 and 11 Dec.
        await ReadAsync<StockChangeResult<ProductDto>>(await shop.Client.PostAsJsonAsync(
            $"/api/shops/{shop.ShopId}/products/{shop.ClassicId}/stock", new { kind = "Count", quantity = 4m, countedOn = "2026-12-01" }, Json));

        var report = await ReadAsync<ImportReport>(await UploadAsync(shop.Client, shop.ShopId, ThreeClassicsSold));

        var alert = Assert.Single(report.NewStockAlerts);
        Assert.Equal(("Classic", 1m, StockAlertLevel.Low), (alert.Name, alert.Quantity, alert.Level)); // 4 - 1 - 2
        var history = await shop.Client.GetFromJsonAsync<List<StockMovementDto>>($"/api/shops/{shop.ShopId}/stock/movements?productId={shop.ClassicId}", Json);
        Assert.Equal(["7002", "7001", null, null], history!.Select(m => m.EtsyOrderId)); // newest first: 2 sales, the count, starting stock
    }

    [Fact]
    public async Task SalesDatedBeforeTheLastCount_DoNotChangeStock()
    {
        // The product was created (and so counted) today; the CSV's sales are from 10-11 Dec 2026,
        // so they're already "inside" today's count. Importing a year of history must not wipe out stock.
        var shop = await CreateWatchShopAsync();

        var report = await ReadAsync<ImportReport>(await UploadAsync(shop.Client, shop.ShopId, ThreeClassicsSold));

        Assert.Equal(2, report.OrdersAdded);
        Assert.Empty(report.NewStockAlerts);
        var classic = await shop.Client.GetFromJsonAsync<ProductDto>($"/api/shops/{shop.ShopId}/products/{shop.ClassicId}", Json);
        Assert.Equal(4, classic!.StockQuantity);
    }

    [Fact]
    public async Task Production_MovesStockFromMaterialsToProduct()
    {
        var shop = await CreateWatchShopAsync();

        var result = await ReadAsync<StockChangeResult<ProductDto>>(
            await shop.Client.PostAsJsonAsync($"/api/shops/{shop.ShopId}/products/{shop.ClassicId}/production", new { quantity = 3 }));

        Assert.Equal(7, result.Item.StockQuantity); // 4 + 3
        // Beads 100 - 54 = 46 (still above 40). Clasps 5 - 3 = 2: newly low.
        var alert = Assert.Single(result.NewAlerts);
        Assert.Equal(("Clasp", 2m), (alert.Name, alert.Quantity));
        var beads = await shop.Client.GetFromJsonAsync<MaterialDto>($"/api/shops/{shop.ShopId}/materials/{shop.BeadsId}", Json);
        Assert.Equal(46m, beads!.StockQuantity);
    }

    [Fact]
    public async Task RestockAndCount_ChangeStock_AndAlertsEndpointFollows()
    {
        var shop = await CreateWatchShopAsync();
        var root = $"/api/shops/{shop.ShopId}";
        await shop.Client.PostAsJsonAsync($"{root}/materials/{shop.ClaspId}/stock", new { kind = "Count", quantity = 1m }, Json);

        var lowBefore = await shop.Client.GetFromJsonAsync<List<StockAlert>>($"{root}/stock/alerts", Json);
        var restock = await ReadAsync<StockChangeResult<MaterialDto>>(
            await shop.Client.PostAsJsonAsync($"{root}/materials/{shop.ClaspId}/stock", new { kind = "Restock", quantity = 20m, note = "Order #55" }, Json));
        var lowAfter = await shop.Client.GetFromJsonAsync<List<StockAlert>>($"{root}/stock/alerts", Json);

        Assert.Equal(["Clasp"], lowBefore!.Select(a => a.Name));
        Assert.Equal(21m, restock.Item.StockQuantity);
        Assert.Empty(lowAfter!);
    }

    [Fact]
    public async Task BadRequests_AreRefusedWithTheRightStatus()
    {
        var shop = await CreateWatchShopAsync();
        var root = $"/api/shops/{shop.ShopId}";

        var digitalWithStock = await shop.Client.PostAsJsonAsync($"{root}/products", new { name = "Print", kind = "Digital", stockQuantity = 5 }, Json);
        var duplicateSku = await shop.Client.PostAsJsonAsync($"{root}/products", new { name = "Copy", sku = "jbw-classic ", kind = "Physical" }, Json);
        var halfAWatch = await shop.Client.PostAsJsonAsync($"{root}/products/{shop.ClassicId}/stock", new { kind = "Restock", quantity = 0.5m }, Json);
        var otherShopsMaterial = await shop.Client.PostAsJsonAsync($"{root}/products",
            new { name = "Odd", kind = "Physical", materials = new[] { new { materialId = int.MaxValue, quantityPerUnit = 1m } } }, Json);

        Assert.Equal(HttpStatusCode.BadRequest, digitalWithStock.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicateSku.StatusCode); // SQL Server compares case-insensitively and we trim
        Assert.Equal(HttpStatusCode.BadRequest, halfAWatch.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, otherShopsMaterial.StatusCode);
    }

    [Fact]
    public async Task SoldProducts_AndUsedMaterials_CantBeDeleted()
    {
        var shop = await CreateWatchShopAsync();
        var root = $"/api/shops/{shop.ShopId}";
        await UploadAsync(shop.Client, shop.ShopId, ThreeClassicsSold);

        Assert.Equal(HttpStatusCode.Conflict, (await shop.Client.DeleteAsync($"{root}/products/{shop.ClassicId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await shop.Client.DeleteAsync($"{root}/materials/{shop.BeadsId}")).StatusCode);
    }

    [Fact]
    public async Task UnsoldProduct_IsDeletedWithItsHistory()
    {
        var shop = await CreateWatchShopAsync();

        var response = await shop.Client.DeleteAsync($"/api/shops/{shop.ShopId}/products/{shop.ClassicId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await factory.WithDbAsync(async db => Assert.False(await db.StockMovements.AnyAsync(m => m.ProductId == shop.ClassicId)));
    }

    [Fact]
    public async Task DeletingAShop_RemovesProductsOrdersAndStockHistory()
    {
        // Checks the database's delete rules: several tables point at products, orders and the shop.
        var shop = await CreateWatchShopAsync();
        await UploadAsync(shop.Client, shop.ShopId, ThreeClassicsSold);
        await shop.Client.PostAsJsonAsync($"/api/shops/{shop.ShopId}/products/{shop.ClassicId}/production", new { quantity = 1 });

        var response = await shop.Client.DeleteAsync($"/api/shops/{shop.ShopId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await factory.WithDbAsync(async db =>
        {
            Assert.False(await db.StockMovements.AnyAsync(m => m.ShopId == shop.ShopId));
            Assert.False(await db.Products.AnyAsync(p => p.ShopId == shop.ShopId));
        });
    }

    [Fact]
    public async Task SomeoneElsesShop_Is404_Everywhere()
    {
        var alice = await CreateWatchShopAsync();
        using var bob = await TestUsers.LoggedInClientAsync(factory);
        var root = $"/api/shops/{alice.ShopId}";

        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"{root}/products")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"{root}/materials")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"{root}/stock/alerts")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsJsonAsync($"{root}/products/{alice.ClassicId}/production", new { quantity = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsJsonAsync($"{root}/materials/{alice.ClaspId}/stock", new { kind = "Restock", quantity = 1m }, Json)).StatusCode);
    }

    [Fact]
    public async Task TwoSimultaneousStockChanges_TheSecondIsRefused_NotSilentlyLost()
    {
        var shop = await CreateWatchShopAsync();

        await factory.WithDbAsync(async first =>
        {
            var stale = await first.Products.SingleAsync(p => p.Id == shop.ClassicId); // read: stock 4

            // Meanwhile someone else records production (stock becomes 5)...
            await factory.WithDbAsync(other => new InventoryService(other).RecordProductionAsync(shop.ClassicId, 1, null));

            // ...so saving the stale copy must fail instead of overwriting 5 with 4 - 1 = 3.
            stale.StockQuantity -= 1;
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => first.SaveChangesAsync());
        });
    }
}
