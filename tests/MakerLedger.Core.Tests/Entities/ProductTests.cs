using MakerLedger.Core.Entities;

namespace MakerLedger.Core.Tests.Entities;

public class ProductTests
{
    [Theory]
    [InlineData(1, 2, true)]   // below threshold
    [InlineData(2, 2, true)]   // exactly at threshold counts as low
    [InlineData(3, 2, false)]  // above threshold
    [InlineData(0, 0, true)]   // sold out with a threshold of zero
    public void IsLowStock_PhysicalProduct_ComparesStockWithThreshold(int stock, int threshold, bool expected)
    {
        var product = new Product { Name = "Watch", Kind = ProductKind.Physical, StockQuantity = stock, LowStockThreshold = threshold };

        Assert.Equal(expected, product.IsLowStock);
    }

    [Fact]
    public void IsLowStock_NoThreshold_IsNeverLow()
    {
        var product = new Product { Name = "Watch", Kind = ProductKind.Physical, StockQuantity = 0, LowStockThreshold = null };

        Assert.False(product.IsLowStock);
    }

    [Fact]
    public void MaterialCostPerUnit_AddsUpTheRecipe()
    {
        var watch = new Product { Name = "Classic", Kind = ProductKind.Physical };
        watch.Materials.AddRange([
            new ProductMaterial { QuantityPerUnit = 18, Material = new Material { Name = "Bead", Unit = "piece", UnitCostCad = 0.375m } },
            new ProductMaterial { QuantityPerUnit = 1, Material = new Material { Name = "Face", Unit = "piece", UnitCostCad = 6.80m } },
            new ProductMaterial { QuantityPerUnit = 1, Material = new Material { Name = "Clasp", Unit = "piece", UnitCostCad = 1.15m } },
            new ProductMaterial { QuantityPerUnit = 1, Material = new Material { Name = "Box", Unit = "piece", UnitCostCad = 1.90m } },
        ]);

        // 18 x 0.375 = 6.75, + 6.80 + 1.15 + 1.90 = 16.60
        Assert.Equal(16.60m, watch.MaterialCostPerUnitCad);
    }

    [Fact]
    public void MaterialCostPerUnit_DigitalProductWithNoRecipe_IsZero()
    {
        var print = new Product { Name = "Print", Kind = ProductKind.Digital };

        Assert.Equal(0m, print.MaterialCostPerUnitCad);
    }

    [Fact]
    public void DigitalProduct_DoesNotTrackStock_AndIsNeverLow()
    {
        var print = new Product { Name = "Digital print", Kind = ProductKind.Digital };

        Assert.False(print.TracksStock);
        Assert.False(print.IsLowStock);
    }
}
