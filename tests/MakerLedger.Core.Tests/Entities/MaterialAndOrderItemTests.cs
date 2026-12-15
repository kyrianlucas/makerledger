using MakerLedger.Core.Entities;

namespace MakerLedger.Core.Tests.Entities;

public class MaterialAndOrderItemTests
{
    [Theory]
    [InlineData("4.9", "5", true)]
    [InlineData("5", "5", true)]
    [InlineData("5.001", "5", false)]
    public void Material_IsLowStock_WorksWithDecimalQuantities(string stock, string threshold, bool expected)
    {
        var cord = new Material
        {
            Name = "Elastic cord",
            Unit = "metre",
            StockQuantity = decimal.Parse(stock, System.Globalization.CultureInfo.InvariantCulture),
            LowStockThreshold = decimal.Parse(threshold, System.Globalization.CultureInfo.InvariantCulture),
        };

        Assert.Equal(expected, cord.IsLowStock);
    }

    [Fact]
    public void Material_WithoutThreshold_IsNeverLow()
    {
        var beads = new Material { Name = "Beads", Unit = "piece", StockQuantity = 0 };

        Assert.False(beads.IsLowStock);
    }

    [Fact]
    public void OrderItem_LineTotal_IsUnitPriceTimesQuantity_WithExactDecimals()
    {
        var item = new OrderItem { EtsyTransactionId = "1", ItemName = "Print", UnitPrice = 0.10m, Quantity = 3 };

        // With double this would be 0.30000000000000004; decimal keeps money exact.
        Assert.Equal(0.30m, item.LineTotal);
    }
}
