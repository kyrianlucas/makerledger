namespace MakerLedger.Core.Importing;

/// <summary>
/// Anything that can produce Etsy orders: a CSV export today, the Etsy Open API v3 later.
/// The importer only talks to this interface, so adding the API means writing ONE new class
/// (e.g. EtsyApiOrderSource) and changing nothing else. See docs/etsy-api.md.
/// </summary>
public interface IOrderSource
{
    /// <summary>Short label stored with each import, e.g. "Etsy CSV" or "Etsy API".</summary>
    string Name { get; }

    Task<OrderSourceResult> ReadOrdersAsync(CancellationToken cancellationToken = default);
}

/// <summary>What a source read: the orders it understood, and the problems it found (never thrown, always reported).</summary>
public sealed record OrderSourceResult(
    IReadOnlyList<ImportedOrder> Orders,
    IReadOnlyList<ImportProblem> Problems,
    int RowsRead);

/// <summary>One order, in a source-neutral shape. Amounts are in the order's currency.</summary>
public sealed record ImportedOrder(
    string EtsyOrderId,
    DateOnly OrderDate,
    string CurrencyCode,
    decimal DiscountAmount,
    decimal ShippingCharged,
    decimal SalesTax,
    IReadOnlyList<ImportedOrderItem> Items)
{
    public decimal ItemsTotal => Items.Sum(i => i.UnitPrice * i.Quantity);

    public decimal OrderTotal => ItemsTotal - DiscountAmount + ShippingCharged + SalesTax;
}

public sealed record ImportedOrderItem(
    string EtsyTransactionId,
    long? EtsyListingId,
    string? Sku,
    string ItemName,
    int Quantity,
    decimal UnitPrice);

/// <summary>A row or order that couldn't be imported, with the reason in plain English.</summary>
public sealed record ImportProblem(int? LineNumber, string? EtsyOrderId, string Message);
