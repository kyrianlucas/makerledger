namespace MakerLedger.Core.Entities;

/// <summary>
/// One line of a product's "recipe" (bill of materials):
/// e.g. one Jade Bracelet Watch uses 18 jade beads + 1 watch face + 1 clasp.
/// </summary>
public class ProductMaterial
{
    public int ProductId { get; set; }
    public Product? Product { get; set; }

    public int MaterialId { get; set; }
    public Material? Material { get; set; }

    /// <summary>How many units of the material one product uses.</summary>
    public decimal QuantityPerUnit { get; set; }
}
