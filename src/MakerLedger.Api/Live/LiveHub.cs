using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace MakerLedger.Api.Live;

/// <summary>
/// The live connection between the API and each open browser tab (SignalR, at /hubs/live).
///
/// It only talks one way: the server tells the browser "something changed" and the browser reloads what it shows.
/// There are no methods here for the browser to call, so the hub can't be used to change data.
///
/// [Authorize] means only logged-in users can connect (the login cookie is checked when the connection starts).
/// Messages go to Clients.User(userId): every tab that user has open, and nobody else.
/// </summary>
[Authorize]
public sealed class LiveHub : Hub
{
    public const string Path = "/hubs/live";
}

/// <summary>The messages the browser can receive. The names must match the Angular LiveService.</summary>
public static class LiveEvents
{
    /// <summary>Data in a shop changed (new orders, stock, products, fees...). Payload: <see cref="DataChanged"/>.</summary>
    public const string DataChanged = "dataChanged";

    /// <summary>Something just became low or ran out. Payload: <see cref="StockAlertsRaised"/>.</summary>
    public const string StockAlerts = "stockAlerts";
}

/// <summary>Which part of the app changed, so pages can decide whether to reload.</summary>
public enum LiveArea
{
    Shops,
    Orders,
    Products,
    Materials,
    Fees,
}

public sealed record DataChanged(int? ShopId, LiveArea Area);

public sealed record StockAlertsRaised(int ShopId, IReadOnlyList<MakerLedger.Core.Inventory.StockAlert> Alerts);
