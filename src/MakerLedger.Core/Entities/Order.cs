namespace MakerLedger.Core.Entities;

/// <summary>
/// One Etsy order (Etsy calls it a "receipt"). Amounts are in the order's own currency;
/// conversion to CAD happens in the fee engine (Phase 3), which records the rate it used.
/// No buyer name, address or email is stored: profit reports don't need them.
/// </summary>
public class Order
{
    public int Id { get; set; }

    public int ShopId { get; set; }
    public Shop? Shop { get; set; }

    /// <summary>Etsy's order number. Unique per shop: this is what stops the same order being imported twice.</summary>
    public required string EtsyOrderId { get; set; }

    public DateOnly OrderDate { get; set; }

    /// <summary>ISO currency code of the amounts below, e.g. "USD".</summary>
    public required string CurrencyCode { get; set; }

    /// <summary>Sum of item prices before discounts.</summary>
    public decimal ItemsTotal { get; set; }

    public decimal DiscountAmount { get; set; }

    /// <summary>Shipping the buyer paid you.</summary>
    public decimal ShippingCharged { get; set; }

    /// <summary>Sales tax Etsy collected and paid to the government for you. It's never your revenue.</summary>
    public decimal SalesTax { get; set; }

    /// <summary>What the buyer paid in total.</summary>
    public decimal OrderTotal { get; set; }

    /// <summary>What you paid for postage, in CAD (Etsy bills labels in your payment account currency). Null = unknown.</summary>
    public decimal? ShippingLabelCostCad { get; set; }

    /// <summary>True if the sale came from an Etsy Offsite Ad, which adds an extra fee.</summary>
    public bool IsOffsiteAdsSale { get; set; }

    public DateTimeOffset ImportedAt { get; set; }

    /// <summary>The import that brought this order in (null for orders created another way).</summary>
    public int? ImportBatchId { get; set; }
    public ImportBatch? ImportBatch { get; set; }

    public List<OrderItem> Items { get; set; } = [];
}
