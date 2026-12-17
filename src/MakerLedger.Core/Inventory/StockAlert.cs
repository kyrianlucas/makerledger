using MakerLedger.Core.Entities;

namespace MakerLedger.Core.Inventory;

public enum StockItemType
{
    Product = 0,
    Material = 1,
}

public enum StockAlertLevel
{
    /// <summary>At or below your low-stock threshold.</summary>
    Low = 0,

    /// <summary>Nothing left (or below zero: more was sold than you had, so your count is probably off).</summary>
    Out = 1,
}

/// <summary>"You're running low on X." Only items with a low-stock threshold ever raise one.</summary>
public sealed record StockAlert(
    StockItemType ItemType,
    int ItemId,
    string Name,
    decimal Quantity,
    decimal Threshold,
    string Unit,
    StockAlertLevel Level)
{
    public static StockAlert? For(Product product)
    {
        ArgumentNullException.ThrowIfNull(product);
        if (!product.IsLowStock)
        {
            return null;
        }

        var stock = product.StockQuantity!.Value;
        return new StockAlert(StockItemType.Product, product.Id, product.Name, stock, product.LowStockThreshold!.Value, "unit",
            stock <= 0 ? StockAlertLevel.Out : StockAlertLevel.Low);
    }

    public static StockAlert? For(Material material)
    {
        ArgumentNullException.ThrowIfNull(material);
        if (!material.IsLowStock)
        {
            return null;
        }

        return new StockAlert(StockItemType.Material, material.Id, material.Name, material.StockQuantity, material.LowStockThreshold!.Value,
            material.Unit, material.StockQuantity <= 0 ? StockAlertLevel.Out : StockAlertLevel.Low);
    }
}
