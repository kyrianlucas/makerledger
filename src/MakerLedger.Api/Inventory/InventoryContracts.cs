using System.ComponentModel.DataAnnotations;
using MakerLedger.Core.Entities;
using MakerLedger.Core.Inventory;
using MakerLedger.Infrastructure.Inventory;

namespace MakerLedger.Api.Inventory;

// ---------- Products ----------

/// <summary>One line of a recipe: "one watch uses 18 of material #3".</summary>
public sealed record RecipeLine(int MaterialId, [Range(0.001, 100_000)] decimal QuantityPerUnit);

/// <summary>
/// New product. StockQuantity: a number = made ahead (you keep finished ones); empty = made to order.
/// Digital products must leave stock, threshold and materials empty.
/// </summary>
public sealed record CreateProductRequest(
    [Required, StringLength(200, MinimumLength = 1)] string Name,
    [StringLength(64)] string? Sku,
    long? EtsyListingId,
    ProductKind Kind,
    [Range(0, 1_000_000)] int? StockQuantity,
    [Range(0, 1_000_000)] int? LowStockThreshold,
    IReadOnlyList<RecipeLine>? Materials);

/// <summary>Edit a product. Stock isn't here on purpose: it only changes through stock adjustments, so the history stays complete.</summary>
public sealed record UpdateProductRequest(
    [Required, StringLength(200, MinimumLength = 1)] string Name,
    [StringLength(64)] string? Sku,
    long? EtsyListingId,
    [Range(0, 1_000_000)] int? LowStockThreshold,
    bool IsActive,
    IReadOnlyList<RecipeLine>? Materials);

public sealed record RecipeLineDto(int MaterialId, string Name, string Unit, decimal QuantityPerUnit, decimal UnitCostCad);

public sealed record ProductDto(
    int Id,
    string Name,
    string? Sku,
    long? EtsyListingId,
    ProductKind Kind,
    string StockMode,
    int? StockQuantity,
    int? LowStockThreshold,
    DateOnly? StockCountedOn,
    bool IsActive,
    bool IsLowStock,
    decimal MaterialCostPerUnitCad,
    IReadOnlyList<RecipeLineDto> Materials)
{
    /// <summary>Product must have Materials and Material loaded.</summary>
    public static ProductDto From(Product p)
    {
        ArgumentNullException.ThrowIfNull(p);
        var mode = p.Kind == ProductKind.Digital ? "Digital" : p.IsMadeAhead ? "MadeAhead" : "MadeToOrder";
        return new ProductDto(p.Id, p.Name, p.Sku, p.EtsyListingId, p.Kind, mode, p.StockQuantity, p.LowStockThreshold, p.StockCountedOn,
            p.IsActive, p.IsLowStock, Math.Round(p.MaterialCostPerUnitCad, 4),
            p.Materials.OrderBy(m => m.Material!.Name)
                .Select(m => new RecipeLineDto(m.MaterialId, m.Material!.Name, m.Material.Unit, m.QuantityPerUnit, m.Material.UnitCostCad))
                .ToList());
    }
}

// ---------- Materials ----------

public sealed record CreateMaterialRequest(
    [Required, StringLength(200, MinimumLength = 1)] string Name,
    [Required, StringLength(20, MinimumLength = 1)] string Unit,
    [Range(0, 1_000_000)] decimal UnitCostCad,
    [Range(0, 100_000_000)] decimal StockQuantity,
    [Range(0, 100_000_000)] decimal? LowStockThreshold);

/// <summary>Edit a material. Like products, stock changes only through stock adjustments.</summary>
public sealed record UpdateMaterialRequest(
    [Required, StringLength(200, MinimumLength = 1)] string Name,
    [Required, StringLength(20, MinimumLength = 1)] string Unit,
    [Range(0, 1_000_000)] decimal UnitCostCad,
    [Range(0, 100_000_000)] decimal? LowStockThreshold);

public sealed record MaterialDto(
    int Id,
    string Name,
    string Unit,
    decimal UnitCostCad,
    decimal StockQuantity,
    decimal? LowStockThreshold,
    DateOnly? StockCountedOn,
    bool IsLowStock,
    int UsedByProducts);

// ---------- Stock ----------

/// <summary>Restock = add Quantity. Count = stock is now exactly Quantity (CountedOn defaults to today, UTC).</summary>
public sealed record StockAdjustmentRequest(
    StockAdjustmentKind Kind,
    [Range(0, 100_000_000)] decimal Quantity,
    DateOnly? CountedOn,
    [StringLength(500)] string? Note);

public sealed record ProductionRequest([Range(1, 10_000)] int Quantity, [StringLength(500)] string? Note);

/// <summary>The item after the change, plus any alerts the change caused (empty if none).</summary>
public sealed record StockChangeResult<T>(T Item, IReadOnlyList<StockAlert> NewAlerts) : IRaisesStockAlerts
{
    IReadOnlyList<StockAlert> IRaisesStockAlerts.RaisedAlerts => NewAlerts;
}

public sealed record StockMovementDto(
    long Id,
    DateTimeOffset CreatedAt,
    StockMovementReason Reason,
    StockItemType ItemType,
    int ItemId,
    string ItemName,
    decimal Change,
    decimal QuantityAfter,
    string? EtsyOrderId,
    string? Note);
