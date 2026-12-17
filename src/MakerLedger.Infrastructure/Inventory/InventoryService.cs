using MakerLedger.Core.Entities;
using MakerLedger.Core.Inventory;
using MakerLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Infrastructure.Inventory;

/// <summary>A stock request that doesn't make sense (e.g. restocking a digital product). The API answers 400.</summary>
public sealed class InvalidStockRequestException(string message) : Exception(message);

/// <summary>Someone else changed the same stock at the same moment. The API answers 409; just try again.</summary>
public sealed class StockConflictException(string message, Exception inner) : Exception(message, inner);

public enum StockAdjustmentKind
{
    /// <summary>Add this many (you bought or made more).</summary>
    Restock = 0,

    /// <summary>Set stock to exactly this many (you counted the shelf).</summary>
    Count = 1,
}

/// <summary>
/// Every change to stock goes through here, so each one writes a StockMovement (the history)
/// and we can tell which items have just become low.
///
/// The rules, by product type:
///   Digital        : no stock at all. A sale changes nothing.
///   Made ahead     : (physical, has a stock number) a sale takes units off the shelf.
///                    Materials are used when you record a production run ("I made 5").
///   Made to order  : (physical, no stock number) a sale uses up the materials in the recipe.
/// Sales dated before an item's last count are skipped: the count already includes them.
/// Stock may go below zero: the sale really happened, so we record it and raise an "Out" alert
/// (it usually means the count needs fixing).
/// </summary>
public sealed class InventoryService(MakerLedgerDbContext db)
{
    /// <summary>
    /// Applies imported sales to stock. Doesn't save: the importer saves orders and stock in ONE transaction.
    /// Order items must have Product (with Materials and Material) set.
    /// Returns the alerts that are NEW because of these sales.
    /// </summary>
    public IReadOnlyList<StockAlert> ApplySales(IEnumerable<Order> orders)
    {
        ArgumentNullException.ThrowIfNull(orders);
        var watcher = new AlertWatcher();
        var now = DateTimeOffset.UtcNow;

        foreach (var order in orders)
        {
            foreach (var item in order.Items)
            {
                var product = item.Product;
                if (product is null || !product.TracksStock)
                {
                    continue; // unmatched or digital
                }

                if (product.IsMadeAhead)
                {
                    if (CountsAgainstStock(product.StockCountedOn, order.OrderDate))
                    {
                        watcher.Watch(product);
                        product.StockQuantity -= item.Quantity;
                        AddMovement(product, -item.Quantity, StockMovementReason.Sale, now, order: order);
                    }

                    continue;
                }

                foreach (var line in product.Materials)
                {
                    var material = line.Material ?? throw new InvalidOperationException("Load ProductMaterial.Material before applying sales.");
                    if (CountsAgainstStock(material.StockCountedOn, order.OrderDate))
                    {
                        watcher.Watch(material);
                        var used = line.QuantityPerUnit * item.Quantity;
                        material.StockQuantity -= used;
                        AddMovement(material, -used, StockMovementReason.Sale, now, order: order);
                    }
                }
            }
        }

        return watcher.NewAlerts();
    }

    /// <summary>"I made N of this product": product stock up, each material in the recipe down. Saves.</summary>
    public async Task<IReadOnlyList<StockAlert>> RecordProductionAsync(int productId, int quantity, string? note, CancellationToken ct = default)
    {
        if (quantity <= 0)
        {
            throw new InvalidStockRequestException("Quantity made must be at least 1.");
        }

        var product = await LoadProductAsync(productId, ct);
        if (!product.IsMadeAhead)
        {
            throw new InvalidStockRequestException(product.TracksStock
                ? "This product is made to order (no stock number). Set its stock with a count first if you make it ahead."
                : "Digital products have no stock.");
        }

        var watcher = new AlertWatcher();
        var now = DateTimeOffset.UtcNow;

        product.StockQuantity += quantity;
        AddMovement(product, quantity, StockMovementReason.Production, now, note);

        foreach (var line in product.Materials)
        {
            var material = line.Material!;
            watcher.Watch(material);
            var used = line.QuantityPerUnit * quantity;
            material.StockQuantity -= used;
            AddMovement(material, -used, StockMovementReason.Production, now, $"Made {quantity} x {product.Name}");
        }

        await SaveAsync(ct);
        return watcher.NewAlerts();
    }

    /// <summary>Restock (add) or Count (set) a product's stock. A count on a made-to-order product makes it "made ahead". Saves.</summary>
    public async Task<IReadOnlyList<StockAlert>> AdjustProductAsync(
        int productId, StockAdjustmentKind kind, int quantity, DateOnly? countedOn, string? note, CancellationToken ct = default)
    {
        var product = await LoadProductAsync(productId, ct);
        if (!product.TracksStock)
        {
            throw new InvalidStockRequestException("Digital products have no stock.");
        }

        var watcher = new AlertWatcher();
        watcher.Watch(product);

        int change;
        if (kind == StockAdjustmentKind.Restock)
        {
            if (quantity <= 0) throw new InvalidStockRequestException("Restock quantity must be at least 1.");
            if (!product.IsMadeAhead) throw new InvalidStockRequestException("This product has no stock number yet. Do a count first.");
            change = quantity;
            product.StockQuantity += quantity;
        }
        else
        {
            if (quantity < 0) throw new InvalidStockRequestException("A count can't be negative.");
            change = quantity - (product.StockQuantity ?? 0);
            product.StockQuantity = quantity;
            product.StockCountedOn = countedOn ?? Today;
        }

        AddMovement(product, change, ToReason(kind), DateTimeOffset.UtcNow, note);
        await SaveAsync(ct);
        return watcher.NewAlerts();
    }

    /// <summary>Restock (add) or Count (set) a material's stock. Saves.</summary>
    public async Task<IReadOnlyList<StockAlert>> AdjustMaterialAsync(
        int materialId, StockAdjustmentKind kind, decimal quantity, DateOnly? countedOn, string? note, CancellationToken ct = default)
    {
        var material = await db.Materials.SingleAsync(m => m.Id == materialId, ct);

        var watcher = new AlertWatcher();
        watcher.Watch(material);

        decimal change;
        if (kind == StockAdjustmentKind.Restock)
        {
            if (quantity <= 0) throw new InvalidStockRequestException("Restock quantity must be above 0.");
            change = quantity;
            material.StockQuantity += quantity;
        }
        else
        {
            if (quantity < 0) throw new InvalidStockRequestException("A count can't be negative.");
            change = quantity - material.StockQuantity;
            material.StockQuantity = quantity;
            material.StockCountedOn = countedOn ?? Today;
        }

        AddMovement(material, change, ToReason(kind), DateTimeOffset.UtcNow, note);
        await SaveAsync(ct);
        return watcher.NewAlerts();
    }

    /// <summary>Everything in the shop that is low or out right now, worst first.</summary>
    public async Task<IReadOnlyList<StockAlert>> GetCurrentAlertsAsync(int shopId, CancellationToken ct = default)
    {
        var products = await db.Products.AsNoTracking()
            .Where(p => p.ShopId == shopId && p.IsActive && p.StockQuantity != null && p.LowStockThreshold != null && p.StockQuantity <= p.LowStockThreshold)
            .ToListAsync(ct);
        var materials = await db.Materials.AsNoTracking()
            .Where(m => m.ShopId == shopId && m.LowStockThreshold != null && m.StockQuantity <= m.LowStockThreshold)
            .ToListAsync(ct);

        return products.Select(StockAlert.For)
            .Concat(materials.Select(StockAlert.For))
            .OfType<StockAlert>()
            .OrderByDescending(a => a.Level)
            .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>A sale counts against stock unless it happened before the last count (the count already includes it).</summary>
    public static bool CountsAgainstStock(DateOnly? countedOn, DateOnly saleDate) => countedOn is null || saleDate >= countedOn;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static StockMovementReason ToReason(StockAdjustmentKind kind) =>
        kind == StockAdjustmentKind.Restock ? StockMovementReason.Restock : StockMovementReason.Count;

    private Task<Product> LoadProductAsync(int productId, CancellationToken ct) =>
        db.Products.Include(p => p.Materials).ThenInclude(pm => pm.Material).SingleAsync(p => p.Id == productId, ct);

    private void AddMovement(Product product, decimal change, StockMovementReason reason, DateTimeOffset at, string? note = null, Order? order = null) =>
        db.StockMovements.Add(new StockMovement
        {
            ShopId = product.ShopId,
            Product = product,
            Change = change,
            QuantityAfter = product.StockQuantity ?? 0,
            Reason = reason,
            Order = order,
            Note = note,
            CreatedAt = at,
        });

    private void AddMovement(Material material, decimal change, StockMovementReason reason, DateTimeOffset at, string? note = null, Order? order = null) =>
        db.StockMovements.Add(new StockMovement
        {
            ShopId = material.ShopId,
            Material = material,
            Change = change,
            QuantityAfter = material.StockQuantity,
            Reason = reason,
            Order = order,
            Note = note,
            CreatedAt = at,
        });

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new StockConflictException("This stock was changed by someone else at the same moment. Reload and try again.", ex);
        }
    }

    /// <summary>Remembers each item's alert level before a change, then reports only alerts that appeared or got worse.</summary>
    private sealed class AlertWatcher
    {
        private readonly Dictionary<Product, StockAlertLevel?> _products = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<Material, StockAlertLevel?> _materials = new(ReferenceEqualityComparer.Instance);

        public void Watch(Product product) => _products.TryAdd(product, StockAlert.For(product)?.Level);

        public void Watch(Material material) => _materials.TryAdd(material, StockAlert.For(material)?.Level);

        public List<StockAlert> NewAlerts() =>
            _products.Select(p => (Before: p.Value, Now: StockAlert.For(p.Key)))
                .Concat(_materials.Select(m => (Before: m.Value, Now: StockAlert.For(m.Key))))
                .Where(x => x.Now is not null && (x.Before is null || x.Now.Level > x.Before))
                .Select(x => x.Now!)
                .OrderByDescending(a => a.Level)
                .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
    }
}
