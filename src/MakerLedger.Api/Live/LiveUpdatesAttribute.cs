using MakerLedger.Api.Auth;
using MakerLedger.Core.Inventory;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace MakerLedger.Api.Live;

/// <summary>
/// Put this on a controller to tell the user's open tabs whenever one of its actions changes data.
///
/// It runs after each action. If the request changed something (POST/PUT/DELETE) and succeeded (2xx), it sends
/// "dataChanged" with the shop id and <see cref="Area"/>. If the result raised stock alerts (an import, a count,
/// production...), it also sends "stockAlerts".
///
/// Doing this in one filter, instead of in every action, means no action can forget it.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class LiveUpdatesAttribute(LiveArea area) : Attribute, IFilterFactory
{
    public LiveArea Area { get; } = area;

    public bool IsReusable => false;

    public IFilterMetadata CreateInstance(IServiceProvider serviceProvider) =>
        new LiveUpdatesFilter(Area, serviceProvider.GetRequiredService<LiveNotifier>());

    private sealed class LiveUpdatesFilter(LiveArea area, LiveNotifier notifier) : IAsyncActionFilter
    {
        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var executed = await next();

            if (HttpMethods.IsGet(context.HttpContext.Request.Method) || executed.Exception is not null || !Succeeded(executed.Result))
            {
                return;
            }

            var userId = context.HttpContext.User.GetUserId();
            var shopId = ShopId(context);
            var ct = context.HttpContext.RequestAborted;

            await notifier.DataChangedAsync(userId, shopId, area, ct);

            if (shopId is int id && executed.Result is ObjectResult { Value: IRaisesStockAlerts raised })
            {
                await notifier.StockAlertsAsync(userId, id, raised.RaisedAlerts, ct);
            }
        }

        /// <summary>Shop-level routes use {shopId}; the shops controller itself uses {id}.</summary>
        private int? ShopId(ActionExecutingContext context)
        {
            var key = area == LiveArea.Shops ? "id" : "shopId";
            return context.RouteData.Values.TryGetValue(key, out var value) && int.TryParse(value?.ToString(), out var id) ? id : null;
        }

        private static bool Succeeded(IActionResult? result) => result switch
        {
            // ActionResult<T> returning a value becomes an ObjectResult with no status code, which means 200.
            ObjectResult o => o.StatusCode is null or >= 200 and < 300,
            IStatusCodeActionResult s => s.StatusCode is >= 200 and < 300,
            _ => false,
        };
    }
}
