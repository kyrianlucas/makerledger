namespace MakerLedger.Core.Entities;

public enum StockMovementReason
{
    /// <summary>An imported Etsy sale used up a product (made ahead) or its materials (made to order).</summary>
    Sale = 0,

    /// <summary>You made products: product stock up, materials down.</summary>
    Production = 1,

    /// <summary>You bought or made more: stock up.</summary>
    Restock = 2,

    /// <summary>You counted what's on the shelf: stock set to that number.</summary>
    Count = 3,
}

/// <summary>
/// One line in the stock history ("ledger"): every change to a product's or material's stock writes one.
/// Stock numbers on Product/Material are the running total; these rows explain how it got there.
/// Exactly one of ProductId / MaterialId is set.
/// </summary>
public class StockMovement
{
    public long Id { get; set; }

    public int ShopId { get; set; }
    public Shop? Shop { get; set; }

    public int? ProductId { get; set; }
    public Product? Product { get; set; }

    public int? MaterialId { get; set; }
    public Material? Material { get; set; }

    /// <summary>How much stock changed: negative when used up or sold, positive when added.</summary>
    public decimal Change { get; set; }

    /// <summary>Stock right after this change, so the history reads like a bank statement.</summary>
    public decimal QuantityAfter { get; set; }

    public StockMovementReason Reason { get; set; }

    /// <summary>The order that caused it (for sales).</summary>
    public int? OrderId { get; set; }
    public Order? Order { get; set; }

    public string? Note { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
