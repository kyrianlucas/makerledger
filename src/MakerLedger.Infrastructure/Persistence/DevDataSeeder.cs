using MakerLedger.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Infrastructure.Persistence;

/// <summary>
/// Gives the development demo user two made-up shops, so there's something to look at.
/// All names and numbers are invented. Runs only in Development, and does nothing if the owner already has a shop.
/// Orders aren't seeded here: they arrive through the sample CSV files in Phase 4.
/// </summary>
public static class DevDataSeeder
{
    public static async Task SeedAsync(MakerLedgerDbContext db, string ownerId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerId);

        if (await db.Shops.AnyAsync(s => s.OwnerId == ownerId, cancellationToken))
        {
            return;
        }

        db.Shops.AddRange(BuildJadeShop(ownerId), BuildPrintShop(ownerId));
        await db.SaveChangesAsync(cancellationToken);
    }

    private static Shop BuildJadeShop(string ownerId)
    {
        var shop = new Shop { OwnerId = ownerId, Name = "Demo: Jade & Hour", CurrencyCode = "CAD" };

        // Stock was "counted" on 1 Dec 2026, so importing the sample CSV only subtracts the December sales
        // (9 Classic, 3 Petite): Classic 11 -> 2 and Petite 4 -> 1, both low, which shows off the alerts.
        var countedOn = new DateOnly(2026, 12, 1);

        var beads = new Material { Name = "Jade bead 8mm", Unit = "piece", UnitCostCad = 0.3750m, StockQuantity = 420, LowStockThreshold = 150, StockCountedOn = countedOn };
        var face = new Material { Name = "Watch face, gold tone", Unit = "piece", UnitCostCad = 6.80m, StockQuantity = 14, LowStockThreshold = 5, StockCountedOn = countedOn };
        var clasp = new Material { Name = "Magnetic clasp", Unit = "piece", UnitCostCad = 1.15m, StockQuantity = 9, LowStockThreshold = 10, StockCountedOn = countedOn }; // already low: demo alert
        var cord = new Material { Name = "Elastic cord", Unit = "metre", UnitCostCad = 0.40m, StockQuantity = 25.5m, LowStockThreshold = 5, StockCountedOn = countedOn };
        var box = new Material { Name = "Gift box", Unit = "piece", UnitCostCad = 1.90m, StockQuantity = 30, LowStockThreshold = 10, StockCountedOn = countedOn };
        shop.Materials.AddRange([beads, face, clasp, cord, box]);

        var classic = new Product { Name = "Jade Bracelet Watch, Classic", Sku = "JBW-CLASSIC", Kind = ProductKind.Physical, StockQuantity = 11, LowStockThreshold = 2, StockCountedOn = countedOn };
        classic.Materials.AddRange([
            new ProductMaterial { Material = beads, QuantityPerUnit = 18 },
            new ProductMaterial { Material = face, QuantityPerUnit = 1 },
            new ProductMaterial { Material = clasp, QuantityPerUnit = 1 },
            new ProductMaterial { Material = box, QuantityPerUnit = 1 },
        ]);

        var stretch = new Product { Name = "Jade Stretch Watch, Petite", Sku = "JBW-PETITE", Kind = ProductKind.Physical, StockQuantity = 4, LowStockThreshold = 2, StockCountedOn = countedOn };
        stretch.Materials.AddRange([
            new ProductMaterial { Material = beads, QuantityPerUnit = 14 },
            new ProductMaterial { Material = face, QuantityPerUnit = 1 },
            new ProductMaterial { Material = cord, QuantityPerUnit = 0.3m },
            new ProductMaterial { Material = box, QuantityPerUnit = 1 },
        ]);

        shop.Products.AddRange([classic, stretch]);
        return shop;
    }

    private static Shop BuildPrintShop(string ownerId)
    {
        // A USD shop, so currency conversion to CAD has something to do.
        var shop = new Shop { OwnerId = ownerId, Name = "Demo: Pixel Meadow Prints", CurrencyCode = "USD" };

        shop.Products.AddRange([
            new Product { Name = "Misty Mountains Digital Print", Sku = "DP-MISTY", Kind = ProductKind.Digital },
            new Product { Name = "Koi Pond Watercolour Printable Set", Sku = "DP-KOI-SET", Kind = ProductKind.Digital },
            new Product { Name = "Botanical Line Art Bundle", Sku = "DP-BOTANIC", Kind = ProductKind.Digital },
        ]);

        return shop;
    }
}
