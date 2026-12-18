using MakerLedger.Core.Inventory;
using Microsoft.AspNetCore.SignalR;

namespace MakerLedger.Api.Live;

/// <summary>
/// Sends live messages to one user's open browser tabs.
///
/// A live message is a nice extra, never the main result: the change is already saved when we get here.
/// So if sending fails (e.g. a network blip), we log it and carry on instead of failing the user's request.
/// </summary>
public sealed partial class LiveNotifier(IHubContext<LiveHub> hub, ILogger<LiveNotifier> logger)
{
    public async Task DataChangedAsync(string userId, int? shopId, LiveArea area, CancellationToken ct = default)
    {
        try
        {
            await hub.Clients.User(userId).SendAsync(LiveEvents.DataChanged, new DataChanged(shopId, area), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogSendFailed(logger, ex, LiveEvents.DataChanged);
        }
    }

    public async Task StockAlertsAsync(string userId, int shopId, IReadOnlyList<StockAlert> alerts, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(alerts);
        if (alerts.Count == 0) return;

        try
        {
            await hub.Clients.User(userId).SendAsync(LiveEvents.StockAlerts, new StockAlertsRaised(shopId, alerts), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogSendFailed(logger, ex, LiveEvents.StockAlerts);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not send the live '{Event}' message.")]
    private static partial void LogSendFailed(ILogger logger, Exception exception, string @event);
}
