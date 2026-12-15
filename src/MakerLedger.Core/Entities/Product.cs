namespace MakerLedger.Core.Entities;

public enum ProductKind
{
    /// <summary>Made and shipped: has stock and uses materials (e.g. a jade bracelet watch).</summary>
    Physical = 0,

    /// <summary>A download (e.g. a digital art print): no stock, no materials, but Etsy fees still apply.</summary>
    Digital = 1,
}

/// <summary>Something the shop sells. Usually matches one Etsy listing.</summary>
public class Product
{
    public int Id { get; set; }

    public int ShopId { get; set; }
    public Shop? Shop { get; set; }

    public required string Name { get; set; }

    /// <summary>Your own stock-keeping code. Etsy exports include it, so the CSV importer uses it to match orders.</summary>
    public string? Sku { get; set; }

    public long? EtsyListingId { get; set; }

    public ProductKind Kind { get; set; }

    /// <summary>Units on hand. Always null for digital products.</summary>
    public int? StockQuantity { get; set; }

    /// <summary>Warn when stock falls to this number or below. Null means "never warn".</summary>
    public int? LowStockThreshold { get; set; }

    /// <summary>Archived products stay in old orders and reports but are hidden from day-to-day lists.</summary>
    public bool IsActive { get; set; } = true;

    public List<ProductMaterial> Materials { get; set; } = [];

    public bool TracksStock => Kind == ProductKind.Physical;

    /// <summary>
    /// Cost of the materials in ONE unit, in CAD, from the product's recipe (Materials must be loaded).
    /// Not rounded: rounding happens once, on the order total.
    /// </summary>
    public decimal MaterialCostPerUnitCad =>
        Materials.Sum(pm => pm.QuantityPerUnit * (pm.Material?.UnitCostCad
            ?? throw new InvalidOperationException("Load ProductMaterial.Material before reading MaterialCostPerUnitCad.")));

    public bool IsLowStock =>
        TracksStock
        && StockQuantity is int stock
        && LowStockThreshold is int threshold
        && stock <= threshold;
}
