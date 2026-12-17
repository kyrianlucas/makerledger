using MakerLedger.Core.Entities;
using MakerLedger.Core.Inventory;
using MakerLedger.Infrastructure.Importing;
using MakerLedger.Infrastructure.Inventory;
using MakerLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Infrastructure.Tests.Inventory;

/// <summary>
/// Uses the demo "Jade &amp; Hour" shop. Its stock was counted on 1 Dec 2026:
///   Classic 11 (alert at 2), Petite 4 (alert at 2);
///   beads 420 (150), watch face 14 (5), clasp 9 (10, so already low), cord 25.5 (5), gift box 30 (10).
/// The jade sample CSV has 9 Classic and 3 Petite sales in December, all quantity 1.
/// Every expected number below is worked out by hand from those figures.
/// </summary>
public class InventoryServiceTests
{
    private const string JadeSample = "demo-jade-and-hour_order-items_2026.csv";

    private sealed record Demo(MakerLedgerDbContext Db, InventoryService Inventory, int ShopId)
    {
        public Task<Product> ProductAsync(string sku) => Db.Products.SingleAsync(p => p.ShopId == ShopId && p.Sku == sku);

        public Task<Material> MaterialAsync(string name) => Db.Materials.SingleAsync(m => m.ShopId == ShopId && m.Name == name);
    }

    private static async Task<Demo> CreateDemoAsync()
    {
        var db = new MakerLedgerDbContext(new DbContextOptionsBuilder<MakerLedgerDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await DevDataSeeder.SeedAsync(db, "user-1");
        var shopId = await db.Shops.Where(s => s.CurrencyCode == "CAD").Select(s => s.Id).SingleAsync();
        return new Demo(db, new InventoryService(db), shopId);
    }

    private static async Task<ImportReport> ImportJadeSampleAsync(Demo demo)
    {
        await using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "samples", JadeSample));
        return await new OrderImporter(demo.Db, demo.Inventory).ImportAsync(demo.ShopId, new EtsyCsvOrderSource(file), JadeSample);
    }

    [Fact]
    public async Task Import_SubtractsOnlySalesOnOrAfterTheCountDate()
    {
        var demo = await CreateDemoAsync();

        await ImportJadeSampleAsync(demo);

        Assert.Equal(2, (await demo.ProductAsync("JBW-CLASSIC")).StockQuantity); // 11 - 9 December sales
        Assert.Equal(1, (await demo.ProductAsync("JBW-PETITE")).StockQuantity);  //  4 - 3 December sales
    }

    [Fact]
    public async Task Import_MadeAheadProducts_DoNotUseMaterialsWhenSold()
    {
        // The materials were used when the watches were MADE, not when they're sold.
        var demo = await CreateDemoAsync();

        await ImportJadeSampleAsync(demo);

        Assert.Equal(420m, (await demo.MaterialAsync("Jade bead 8mm")).StockQuantity);
    }

    [Fact]
    public async Task Import_ReportsTheAlertsItCaused()
    {
        var demo = await CreateDemoAsync();

        var report = await ImportJadeSampleAsync(demo);

        // Both watches dropped to their threshold. The clasp was ALREADY low, so it isn't "new".
        Assert.Equal(
            [("Jade Bracelet Watch, Classic", 2m, StockAlertLevel.Low), ("Jade Stretch Watch, Petite", 1m, StockAlertLevel.Low)],
            report.NewStockAlerts.Select(a => (a.Name, a.Quantity, a.Level)));
    }

    [Fact]
    public async Task Import_WritesOneHistoryLinePerSale_AndReimportingChangesNothing()
    {
        var demo = await CreateDemoAsync();
        await ImportJadeSampleAsync(demo);

        var second = await ImportJadeSampleAsync(demo);

        Assert.Empty(second.NewStockAlerts);
        Assert.Equal(12, await demo.Db.StockMovements.CountAsync(m => m.Reason == StockMovementReason.Sale));
        Assert.Equal(2, (await demo.ProductAsync("JBW-CLASSIC")).StockQuantity);
    }

    [Fact]
    public async Task MadeToOrderProduct_UsesUpItsMaterialsWhenSold()
    {
        var demo = await CreateDemoAsync();
        var beads = await demo.MaterialAsync("Jade bead 8mm");
        var box = await demo.MaterialAsync("Gift box");
        var custom = new Product { ShopId = demo.ShopId, Name = "Custom jade watch", Kind = ProductKind.Physical }; // no stock number
        custom.Materials.AddRange([
            new ProductMaterial { Material = beads, QuantityPerUnit = 18 },
            new ProductMaterial { Material = box, QuantityPerUnit = 1 },
        ]);
        var order = new Order { ShopId = demo.ShopId, EtsyOrderId = "1", CurrencyCode = "CAD", OrderDate = new DateOnly(2026, 12, 5) };
        order.Items.Add(new OrderItem { EtsyTransactionId = "1", ItemName = "Custom", Quantity = 2, UnitPrice = 120, Product = custom });

        demo.Inventory.ApplySales([order]);

        Assert.Equal(384m, beads.StockQuantity); // 420 - 18 x 2
        Assert.Equal(28m, box.StockQuantity);    //  30 -  1 x 2
    }

    [Fact]
    public async Task DigitalProducts_NeverChangeStock()
    {
        var demo = await CreateDemoAsync();
        var print = await demo.Db.Products.FirstAsync(p => p.Kind == ProductKind.Digital);
        var order = new Order { ShopId = print.ShopId, EtsyOrderId = "1", CurrencyCode = "USD", OrderDate = new DateOnly(2026, 12, 5) };
        order.Items.Add(new OrderItem { EtsyTransactionId = "1", ItemName = "Print", Quantity = 3, UnitPrice = 12, Product = print });

        var alerts = demo.Inventory.ApplySales([order]);

        Assert.Empty(alerts);
        Assert.Null(print.StockQuantity);
        Assert.Empty(demo.Db.ChangeTracker.Entries<StockMovement>());
    }

    [Fact]
    public async Task Production_AddsProducts_AndUsesTheRecipe()
    {
        var demo = await CreateDemoAsync();
        var classic = await demo.ProductAsync("JBW-CLASSIC");

        var alerts = await demo.Inventory.RecordProductionAsync(classic.Id, 3, "Sunday batch");

        Assert.Equal(14, classic.StockQuantity);                                         // 11 + 3
        Assert.Equal(366m, (await demo.MaterialAsync("Jade bead 8mm")).StockQuantity);   // 420 - 18 x 3
        Assert.Equal(11m, (await demo.MaterialAsync("Watch face, gold tone")).StockQuantity);
        Assert.Equal(6m, (await demo.MaterialAsync("Magnetic clasp")).StockQuantity);     // was low already: not a new alert
        Assert.Empty(alerts);
    }

    [Fact]
    public async Task Production_ThatRunsMaterialsOut_RaisesNewAndWorseAlerts()
    {
        var demo = await CreateDemoAsync();
        var classic = await demo.ProductAsync("JBW-CLASSIC");

        var alerts = await demo.Inventory.RecordProductionAsync(classic.Id, 10, null);

        // Clasp 9 - 10 = -1: Low -> Out (worse, so reported). Face 14 - 10 = 4: newly Low. Beads 240 and boxes 20 are fine.
        Assert.Equal(
            [("Magnetic clasp", -1m, StockAlertLevel.Out), ("Watch face, gold tone", 4m, StockAlertLevel.Low)],
            alerts.Select(a => (a.Name, a.Quantity, a.Level)));
    }

    [Fact]
    public async Task Count_SetsStock_RemembersTheDate_AndRecordsTheDifference()
    {
        var demo = await CreateDemoAsync();
        var petite = await demo.ProductAsync("JBW-PETITE");

        await demo.Inventory.AdjustProductAsync(petite.Id, StockAdjustmentKind.Count, 7, new DateOnly(2026, 12, 16), "Shelf count");

        Assert.Equal(7, petite.StockQuantity);
        Assert.Equal(new DateOnly(2026, 12, 16), petite.StockCountedOn);
        var movement = await demo.Db.StockMovements.SingleAsync();
        Assert.Equal((3m, 7m, StockMovementReason.Count), (movement.Change, movement.QuantityAfter, movement.Reason));
    }

    [Fact]
    public async Task Count_OnAMadeToOrderProduct_StartsTrackingItsStock()
    {
        var demo = await CreateDemoAsync();
        var custom = new Product { ShopId = demo.ShopId, Name = "Custom", Kind = ProductKind.Physical };
        demo.Db.Products.Add(custom);
        await demo.Db.SaveChangesAsync();

        await demo.Inventory.AdjustProductAsync(custom.Id, StockAdjustmentKind.Count, 2, null, null);

        Assert.True(custom.IsMadeAhead);
    }

    [Fact]
    public async Task Restock_Material_AddsToStock()
    {
        var demo = await CreateDemoAsync();
        var clasp = await demo.MaterialAsync("Magnetic clasp");

        var alerts = await demo.Inventory.AdjustMaterialAsync(clasp.Id, StockAdjustmentKind.Restock, 50, null, "Bought 50");

        Assert.Equal(59m, clasp.StockQuantity);
        Assert.Empty(alerts); // things getting better is not an alert
    }

    [Fact]
    public async Task NonsenseRequests_AreRefusedWithAReason()
    {
        var demo = await CreateDemoAsync();
        var print = await demo.Db.Products.FirstAsync(p => p.Kind == ProductKind.Digital);
        var classic = await demo.ProductAsync("JBW-CLASSIC");

        await Assert.ThrowsAsync<InvalidStockRequestException>(() => demo.Inventory.AdjustProductAsync(print.Id, StockAdjustmentKind.Restock, 5, null, null));
        await Assert.ThrowsAsync<InvalidStockRequestException>(() => demo.Inventory.RecordProductionAsync(print.Id, 1, null));
        await Assert.ThrowsAsync<InvalidStockRequestException>(() => demo.Inventory.AdjustProductAsync(classic.Id, StockAdjustmentKind.Restock, 0, null, null));
        await Assert.ThrowsAsync<InvalidStockRequestException>(() => demo.Inventory.AdjustProductAsync(classic.Id, StockAdjustmentKind.Count, -1, null, null));
    }

    [Fact]
    public async Task CurrentAlerts_ListEverythingLowRightNow()
    {
        var demo = await CreateDemoAsync();

        var alerts = await demo.Inventory.GetCurrentAlertsAsync(demo.ShopId);

        var only = Assert.Single(alerts);
        Assert.Equal(("Magnetic clasp", StockItemType.Material, 9m), (only.Name, only.ItemType, only.Quantity));
    }

    [Theory]
    [InlineData(null, "2026-01-01", true)]        // never counted: every sale counts
    [InlineData("2026-12-01", "2026-11-30", false)] // sold before the count: the count already includes it
    [InlineData("2026-12-01", "2026-12-01", true)]  // same day: counts (count in the morning, sell in the afternoon)
    [InlineData("2026-12-01", "2026-12-02", true)]
    public void CountsAgainstStock_ComparesSaleDateWithCountDate(string? countedOn, string saleDate, bool expected)
    {
        var counted = countedOn is null ? (DateOnly?)null : DateOnly.Parse(countedOn, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(expected, InventoryService.CountsAgainstStock(counted, DateOnly.Parse(saleDate, System.Globalization.CultureInfo.InvariantCulture)));
    }
}
