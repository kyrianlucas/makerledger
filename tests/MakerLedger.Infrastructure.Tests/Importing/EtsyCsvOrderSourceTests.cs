using System.Text;
using MakerLedger.Core.Importing;
using MakerLedger.Infrastructure.Importing;

namespace MakerLedger.Infrastructure.Tests.Importing;

/// <summary>
/// Expected counts for the sample files were worked out separately with PowerShell's Import-Csv
/// (rows, distinct Order IDs, ...), not taken from this parser's output.
/// </summary>
public class EtsyCsvOrderSourceTests
{
    private static async Task<OrderSourceResult> ReadSampleAsync(string fileName)
    {
        await using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "samples", fileName));
        return await new EtsyCsvOrderSource(file).ReadOrdersAsync();
    }

    private static Task<OrderSourceResult> ReadTextAsync(string csv) =>
        new EtsyCsvOrderSource(new MemoryStream(Encoding.UTF8.GetBytes(csv))).ReadOrdersAsync();

    [Fact]
    public async Task JadeSample_ReadsEveryOrder_WithNoProblems()
    {
        var result = await ReadSampleAsync("demo-jade-and-hour_order-items_2026.csv");

        Assert.Empty(result.Problems);
        Assert.Equal(55, result.RowsRead);
        Assert.Equal(48, result.Orders.Count);
        Assert.Equal(55, result.Orders.Sum(o => o.Items.Count));
        Assert.All(result.Orders, o => Assert.Equal("CAD", o.CurrencyCode));
    }

    [Fact]
    public async Task PrintsSample_ReadsEveryOrder_WithNoProblems()
    {
        var result = await ReadSampleAsync("demo-pixel-meadow-prints_order-items_2026.csv");

        Assert.Empty(result.Problems);
        Assert.Equal(96, result.Orders.Count);
        Assert.Equal(102, result.Orders.Sum(o => o.Items.Count));
    }

    [Fact]
    public async Task MultiItemOrder_CountsShippingOnce_NotOncePerRow()
    {
        var result = await ReadSampleAsync("demo-jade-and-hour_order-items_2026.csv");

        // Order 3412007332 has 2 rows, each saying "Order Shipping 12.00". The order's shipping is 12, not 24.
        var order = result.Orders.Single(o => o.EtsyOrderId == "3412007332");
        Assert.Equal(2, order.Items.Count);
        Assert.Equal(12.00m, order.ShippingCharged);
        Assert.Equal(168.00m, order.ItemsTotal); // 89 + 79
    }

    [Fact]
    public async Task JadeSample_SaleTotalsMatchAnIndependentCount()
    {
        var result = await ReadSampleAsync("demo-jade-and-hour_order-items_2026.csv");

        // Sum over orders of (items - discount + shipping), computed separately with PowerShell: 5298.50
        Assert.Equal(5298.50m, result.Orders.Sum(o => o.ItemsTotal - o.DiscountAmount + o.ShippingCharged));
    }

    [Fact]
    public async Task MessyFile_ImportsTheGoodOrders_AndExplainsEveryBadRow()
    {
        var result = await ReadSampleAsync("messy-example_order-items.csv");

        // Good: 3499000001 ($1,049.00 price), 3499000002 (duplicate row ignored), 3499000008 (multi-line name).
        Assert.Equal(["3499000001", "3499000002", "3499000008"], result.Orders.Select(o => o.EtsyOrderId).Order());
        Assert.Equal(1049.00m, result.Orders.Single(o => o.EtsyOrderId == "3499000001").ItemsTotal);
        Assert.Single(result.Orders.Single(o => o.EtsyOrderId == "3499000002").Items);
        Assert.DoesNotContain('\n', result.Orders.Single(o => o.EtsyOrderId == "3499000008").Items[0].ItemName);

        // Bad: each one reported in plain English, with the order it belongs to.
        Assert.Contains(result.Problems, p => p.EtsyOrderId == "3499000003" && p.Message.Contains("isn't a valid date", StringComparison.Ordinal));
        Assert.Contains(result.Problems, p => p.EtsyOrderId == "3499000004" && p.Message.Contains("Quantity", StringComparison.Ordinal));
        Assert.Contains(result.Problems, p => p.EtsyOrderId is null && p.Message.Contains("no Order ID", StringComparison.Ordinal));
        Assert.Contains(result.Problems, p => p.EtsyOrderId == "3499000006" && p.Message.Contains("different currencies", StringComparison.Ordinal));
        Assert.Contains(result.Problems, p => p.EtsyOrderId == "3499000002" && p.Message.Contains("Duplicate row", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BadRow_SkipsItsWholeOrder_SoNoOrderIsHalfImported()
    {
        const string csv = """
            Order ID,Sale Date,Item Name,Quantity,Price,Currency,Transaction ID
            100,12/01/26,Good item,1,10.00,CAD,1
            100,12/01/26,Bad item,zero,10.00,CAD,2
            """;

        var result = await ReadTextAsync(csv);

        Assert.Empty(result.Orders);
        Assert.Contains(result.Problems, p => p.Message.Contains("Order skipped", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WrongKindOfFile_SaysWhichColumnsAreMissing()
    {
        var result = await ReadTextAsync("Date,Amount,Description\n12/01/26,10.00,Coffee\n");

        Assert.Empty(result.Orders);
        var problem = Assert.Single(result.Problems);
        Assert.Contains("'order id'", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EmptyFile_IsReported_NotCrashed()
    {
        var result = await ReadTextAsync("");

        Assert.Empty(result.Orders);
        Assert.Single(result.Problems);
    }

    [Theory]
    [InlineData("12/01/26")]
    [InlineData("12/01/2026")]
    [InlineData("2026-12-01")]
    public async Task SaleDate_AcceptsEtsysFormats(string date)
    {
        var result = await ReadTextAsync($"Order ID,Sale Date,Item Name,Quantity,Price,Currency,Transaction ID\n1,{date},Item,1,10.00,CAD,1\n");

        Assert.Equal(new DateOnly(2026, 12, 1), Assert.Single(result.Orders).OrderDate);
    }
}
