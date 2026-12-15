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
    public void DigitalProduct_DoesNotTrackStock_AndIsNeverLow()
    {
        var print = new Product { Name = "Digital print", Kind = ProductKind.Digital };

        Assert.False(print.TracksStock);
        Assert.False(print.IsLowStock);
    }
}
