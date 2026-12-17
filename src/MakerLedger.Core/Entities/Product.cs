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

    /// <summary>
    /// Units on hand. Always null for digital products.
    /// For a physical product, null means "made to order": no finished stock, so a sale uses up its materials instead.
    /// </summary>
    public int? StockQuantity { get; set; }

    /// <summary>
    /// The day you last counted this product. Sales dated before it are already reflected in your count,
    /// so importing old orders doesn't subtract them again. Null = no count yet, every sale counts.
    /// </summary>
    public DateOnly? StockCountedOn { get; set; }

    /// <summary>Changes on every update; lets the database refuse two stock updates that would overwrite each other.</summary>
    public byte[]? RowVersion { get; set; }

    /// <summary>Warn when stock falls to this number or below. Null means "never warn".</summary>
    public int? LowStockThreshold { get; set; }

    /// <summary>Archived products stay in old orders and reports but are hidden from day-to-day lists.</summary>
    public bool IsActive { get; set; } = true;

    public List<ProductMaterial> Materials { get; set; } = [];

    public bool TracksStock => Kind == ProductKind.Physical;

    /// <summary>Made ahead and kept on a shelf: a sale takes one off the shelf.</summary>
    public bool IsMadeAhead => TracksStock && StockQuantity is not null;

    /// <summary>Made when someone orders: a sale uses up the materials in the recipe.</summary>
    public bool IsMadeToOrder => TracksStock && StockQuantity is null;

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
