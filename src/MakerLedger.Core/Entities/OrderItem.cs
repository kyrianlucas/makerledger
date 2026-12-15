namespace MakerLedger.Core.Entities;

/// <summary>One line in an order (Etsy calls it a "transaction"): a product and how many were bought.</summary>
public class OrderItem
{
    public int Id { get; set; }

    public int OrderId { get; set; }
    public Order? Order { get; set; }

    /// <summary>Etsy's transaction id. Unique within an order; used to skip duplicates on re-import.</summary>
    public required string EtsyTransactionId { get; set; }

    /// <summary>
    /// The matching product, if we know it. Null when an imported item doesn't match any product yet;
    /// the sale still counts, it just has no material cost until you link it.
    /// </summary>
    public int? ProductId { get; set; }
    public Product? Product { get; set; }

    /// <summary>The listing title at the time of sale (titles change, so we keep a copy).</summary>
    public required string ItemName { get; set; }

    public string? Sku { get; set; }

    public int Quantity { get; set; }

    /// <summary>Price of one unit, in the order's currency.</summary>
    public decimal UnitPrice { get; set; }

    public decimal LineTotal => UnitPrice * Quantity;
}
