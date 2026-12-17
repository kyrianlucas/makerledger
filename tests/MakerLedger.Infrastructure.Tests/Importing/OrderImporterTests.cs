using MakerLedger.Core.Entities;
using MakerLedger.Infrastructure.Importing;
using MakerLedger.Infrastructure.Inventory;
using MakerLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Infrastructure.Tests.Importing;

/// <summary>
/// Importer logic with EF's in-memory database. The database-level duplicate guard (unique index)
/// is covered by the SQL Server API tests.
/// </summary>
public class OrderImporterTests
{
    private const string JadeSample = "demo-jade-and-hour_order-items_2026.csv";

    private static async Task<(MakerLedgerDbContext Db, int JadeShopId)> CreateDbWithDemoShopsAsync()
    {
        var db = new MakerLedgerDbContext(new DbContextOptionsBuilder<MakerLedgerDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await DevDataSeeder.SeedAsync(db, "user-1");
        var jadeId = await db.Shops.Where(s => s.CurrencyCode == "CAD").Select(s => s.Id).SingleAsync();
        return (db, jadeId);
    }

    private static async Task<ImportReport> ImportSampleAsync(MakerLedgerDbContext db, int shopId, string fileName = JadeSample, string? hash = null)
    {
        await using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "samples", fileName));
        return await new OrderImporter(db, new InventoryService(db)).ImportAsync(shopId, new EtsyCsvOrderSource(file), fileName, hash);
    }

    [Fact]
    public async Task FirstImport_AddsAllOrdersAndItems()
    {
        var (db, shopId) = await CreateDbWithDemoShopsAsync();

        var report = await ImportSampleAsync(db, shopId);

        Assert.Equal(48, report.OrdersAdded);
        Assert.Equal(55, report.ItemsAdded);
        Assert.Equal(0, report.OrdersSkippedAsDuplicates);
        Assert.Equal(48, await db.Orders.CountAsync(o => o.ShopId == shopId));
    }

    [Fact]
    public async Task SameFileTwice_AddsNothing_AndSaysWhenItWasFirstImported()
    {
        var (db, shopId) = await CreateDbWithDemoShopsAsync();
        await ImportSampleAsync(db, shopId, hash: new string('a', 64));

        var second = await ImportSampleAsync(db, shopId, hash: new string('a', 64));

        Assert.Equal(0, second.OrdersAdded);
        Assert.Equal(48, second.OrdersSkippedAsDuplicates);
        Assert.NotNull(second.SameFileAlreadyImportedAt);
        Assert.Equal(48, await db.Orders.CountAsync(o => o.ShopId == shopId));
    }

    [Fact]
    public async Task OverlappingExports_OnlyAddTheNewOrders()
    {
        // E.g. you export "last 3 months" every month: most orders are already in.
        var (db, shopId) = await CreateDbWithDemoShopsAsync();
        db.Orders.Add(new Order { ShopId = shopId, EtsyOrderId = "3412007332", CurrencyCode = "CAD", OrderDate = new DateOnly(2026, 7, 27) });
        await db.SaveChangesAsync();

        var report = await ImportSampleAsync(db, shopId);

        Assert.Equal(47, report.OrdersAdded);
        Assert.Equal(1, report.OrdersSkippedAsDuplicates);
    }

    [Fact]
    public async Task Items_AreMatchedToProductsBySku_AndUnknownOnesAreListed()
    {
        var (db, shopId) = await CreateDbWithDemoShopsAsync();

        var report = await ImportSampleAsync(db, shopId);

        // JBW-ROSE isn't a product yet: its 3 rows are kept (they're real sales) but flagged.
        var unmatched = Assert.Single(report.UnmatchedItems);
        Assert.Equal("JBW-ROSE", unmatched.Sku);
        Assert.Equal(3, unmatched.Count);
        Assert.Equal(3, await db.OrderItems.CountAsync(i => i.ProductId == null));
    }

    [Fact]
    public async Task SkuMatch_TeachesTheProductItsEtsyListingId()
    {
        var (db, shopId) = await CreateDbWithDemoShopsAsync();

        await ImportSampleAsync(db, shopId);

        var classic = await db.Products.SingleAsync(p => p.Sku == "JBW-CLASSIC");
        Assert.Equal(1789012345, classic.EtsyListingId);
    }

    [Fact]
    public async Task WrongShop_StillImports_ButWarnsAboutTheCurrency()
    {
        var (db, _) = await CreateDbWithDemoShopsAsync();
        var printsShopId = await db.Shops.Where(s => s.CurrencyCode == "USD").Select(s => s.Id).SingleAsync();

        var report = await ImportSampleAsync(db, printsShopId); // CAD jade orders into the USD prints shop

        Assert.Contains(report.Problems, p => p.Message.Contains("check you picked the right shop", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EveryImport_IsRecordedInTheHistory()
    {
        var (db, shopId) = await CreateDbWithDemoShopsAsync();

        var report = await ImportSampleAsync(db, shopId);

        var batch = await db.ImportBatches.SingleAsync();
        Assert.Equal((report.ImportBatchId, "Etsy CSV", 48, 55), (batch.Id, batch.Source, batch.OrdersAdded, batch.RowsRead));
        Assert.All(await db.Orders.ToListAsync(), o => Assert.Equal(batch.Id, o.ImportBatchId));
    }
}
