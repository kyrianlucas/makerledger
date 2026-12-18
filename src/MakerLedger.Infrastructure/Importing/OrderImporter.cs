using MakerLedger.Core.Entities;
using MakerLedger.Core.Importing;
using MakerLedger.Core.Inventory;
using MakerLedger.Infrastructure.Inventory;
using MakerLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Infrastructure.Importing;

/// <summary>An item whose SKU / listing didn't match any of your products. It still counts as a sale, but has no material cost.</summary>
public sealed record UnmatchedItem(string? Sku, string ItemName, int Count);

/// <summary>What happened during an import, shown to the user afterwards.</summary>
public sealed record ImportReport(
    int ImportBatchId,
    string Source,
    string? FileName,
    DateTimeOffset? SameFileAlreadyImportedAt,
    int RowsRead,
    int OrdersAdded,
    int OrdersSkippedAsDuplicates,
    int ItemsAdded,
    IReadOnlyList<UnmatchedItem> UnmatchedItems,
    IReadOnlyList<ImportProblem> Problems,
    IReadOnlyList<StockAlert> NewStockAlerts) : IRaisesStockAlerts
{
    IReadOnlyList<StockAlert> IRaisesStockAlerts.RaisedAlerts => NewStockAlerts;
}

/// <summary>Thrown when two imports for the same shop collide; the API answers 409 and the user can simply retry.</summary>
public sealed class ConcurrentImportException(string message, Exception inner) : Exception(message, inner);

/// <summary>
/// Saves orders from ANY <see cref="IOrderSource"/> into a shop.
///
/// Duplicates are handled in two layers:
///   1. Before saving, orders whose Etsy Order ID already exists in the shop are skipped (and counted).
///   2. The database's unique index on (ShopId, EtsyOrderId) is the safety net if two imports race.
/// New orders also reduce stock (see InventoryService for the rules).
/// Everything is saved in ONE transaction: an import either fully succeeds or changes nothing.
/// Callers must have checked that the user owns the shop.
/// </summary>
public sealed class OrderImporter(MakerLedgerDbContext db, InventoryService inventory)
{
    private const int MaxProblemsInReport = 200;

    public async Task<ImportReport> ImportAsync(
        int shopId, IOrderSource source, string? fileName = null, string? fileSha256 = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        var read = await source.ReadOrdersAsync(ct);
        var problems = read.Problems.ToList();

        DateTimeOffset? sameFileImportedAt = fileSha256 is null ? null : await db.ImportBatches
            .Where(b => b.ShopId == shopId && b.FileSha256 == fileSha256)
            .OrderBy(b => b.ImportedAt)
            .Select(b => (DateTimeOffset?)b.ImportedAt)
            .FirstOrDefaultAsync(ct);

        // Layer 1: which of these orders are already in the shop?
        var incomingIds = read.Orders.Select(o => o.EtsyOrderId).ToList();
        var existingIds = (await db.Orders
                .Where(o => o.ShopId == shopId && incomingIds.Contains(o.EtsyOrderId))
                .Select(o => o.EtsyOrderId)
                .ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);

        var products = await db.Products
            .Include(p => p.Materials).ThenInclude(pm => pm.Material)
            .Where(p => p.ShopId == shopId)
            .ToListAsync(ct);
        var bySku = products.Where(p => p.Sku is not null)
            .ToDictionary(p => p.Sku!, StringComparer.OrdinalIgnoreCase);
        var byListing = products.Where(p => p.EtsyListingId is not null)
            .GroupBy(p => p.EtsyListingId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        var shopCurrency = await db.Shops.Where(s => s.Id == shopId).Select(s => s.CurrencyCode).SingleAsync(ct);

        var batch = new ImportBatch
        {
            ShopId = shopId,
            Source = source.Name,
            FileName = fileName,
            FileSha256 = fileSha256,
            ImportedAt = DateTimeOffset.UtcNow,
            RowsRead = read.RowsRead,
        };

        var unmatched = new Dictionary<(string? Sku, string Name), int>();
        var addedOrders = new List<Order>();
        foreach (var incoming in read.Orders)
        {
            if (existingIds.Contains(incoming.EtsyOrderId))
            {
                batch.OrdersSkippedAsDuplicates++;
                continue;
            }

            if (!string.Equals(incoming.CurrencyCode, shopCurrency, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add(new ImportProblem(null, incoming.EtsyOrderId,
                    $"Note: order is in {incoming.CurrencyCode} but the shop is set to {shopCurrency}. Imported anyway; check you picked the right shop."));
            }

            var order = new Order
            {
                ShopId = shopId,
                EtsyOrderId = incoming.EtsyOrderId,
                OrderDate = incoming.OrderDate,
                CurrencyCode = incoming.CurrencyCode,
                ItemsTotal = incoming.ItemsTotal,
                DiscountAmount = incoming.DiscountAmount,
                ShippingCharged = incoming.ShippingCharged,
                SalesTax = incoming.SalesTax,
                OrderTotal = incoming.OrderTotal,
                ImportedAt = batch.ImportedAt,
                ImportBatch = batch,
            };

            foreach (var item in incoming.Items)
            {
                var product = Match(item, bySku, byListing);
                if (product is null)
                {
                    var key = (item.Sku, item.ItemName);
                    unmatched[key] = unmatched.GetValueOrDefault(key) + 1;
                }

                order.Items.Add(new OrderItem
                {
                    EtsyTransactionId = item.EtsyTransactionId,
                    ProductId = product?.Id,
                    Product = product,
                    ItemName = item.ItemName,
                    Sku = item.Sku,
                    Quantity = item.Quantity,
                    UnitPrice = item.UnitPrice,
                });
                batch.ItemsAdded++;
            }

            db.Orders.Add(order);
            addedOrders.Add(order);
            batch.OrdersAdded++;
            existingIds.Add(incoming.EtsyOrderId); // the same order twice in one file only counts once
        }

        var newAlerts = inventory.ApplySales(addedOrders);

        batch.UnmatchedItems = unmatched.Values.Sum();
        batch.ProblemCount = problems.Count;
        db.ImportBatches.Add(batch);

        try
        {
            await db.SaveChangesAsync(ct); // one transaction: all or nothing
        }
        catch (DbUpdateException ex)
        {
            db.ChangeTracker.Clear();
            throw new ConcurrentImportException("Another import for this shop saved some of the same orders at the same moment. Please try again.", ex);
        }

        return new ImportReport(
            batch.Id, batch.Source, fileName, sameFileImportedAt, read.RowsRead, batch.OrdersAdded, batch.OrdersSkippedAsDuplicates,
            batch.ItemsAdded,
            unmatched.Select(u => new UnmatchedItem(u.Key.Sku, u.Key.Name, u.Value)).OrderByDescending(u => u.Count).ToList(),
            problems.Take(MaxProblemsInReport).ToList(),
            newAlerts);
    }

    /// <summary>
    /// Match by SKU first (it's yours and stable), then by Etsy listing id.
    /// A SKU match also teaches the product its listing id, so later imports match even without a SKU.
    /// </summary>
    private static Product? Match(ImportedOrderItem item, Dictionary<string, Product> bySku, Dictionary<long, Product> byListing)
    {
        if (item.Sku is not null && bySku.TryGetValue(item.Sku, out var bySkuMatch))
        {
            if (bySkuMatch.EtsyListingId is null && item.EtsyListingId is long listingId && !byListing.ContainsKey(listingId))
            {
                bySkuMatch.EtsyListingId = listingId;
                byListing[listingId] = bySkuMatch;
            }

            return bySkuMatch;
        }

        return item.EtsyListingId is long id && byListing.TryGetValue(id, out var byListingMatch) ? byListingMatch : null;
    }
}
