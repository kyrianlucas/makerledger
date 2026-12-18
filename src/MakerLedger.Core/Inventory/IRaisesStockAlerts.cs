namespace MakerLedger.Core.Inventory;

/// <summary>
/// A result that may have pushed something to (or below) its low-stock threshold, e.g. an import or a stock count.
/// The live-updates filter looks for this to send the alerts to the user's open browser tabs.
/// Implement it explicitly, so the property doesn't appear a second time in the JSON.
/// </summary>
public interface IRaisesStockAlerts
{
    IReadOnlyList<StockAlert> RaisedAlerts { get; }
}
