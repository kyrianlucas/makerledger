namespace MakerLedger.Core.Entities;

/// <summary>A supply used to make products, e.g. jade beads, watch faces, clasps, gift boxes.</summary>
public class Material
{
    public int Id { get; set; }

    public int ShopId { get; set; }
    public Shop? Shop { get; set; }

    public required string Name { get; set; }

    /// <summary>What one unit means, e.g. "piece", "gram", "metre".</summary>
    public required string Unit { get; set; }

    /// <summary>Cost of one unit, in CAD (your reporting currency).</summary>
    public decimal UnitCostCad { get; set; }

    /// <summary>Units on hand. Decimal because some materials are measured (2.5 metres of cord).</summary>
    public decimal StockQuantity { get; set; }

    public decimal? LowStockThreshold { get; set; }

    /// <summary>The day you last counted this material; earlier sales don't use it up again. See Product.StockCountedOn.</summary>
    public DateOnly? StockCountedOn { get; set; }

    public byte[]? RowVersion { get; set; }

    public bool IsLowStock => LowStockThreshold is decimal threshold && StockQuantity <= threshold;
}
