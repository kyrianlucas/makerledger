using MakerLedger.Api.Auth;
using MakerLedger.Core.Reports;
using MakerLedger.Infrastructure.Persistence;
using MakerLedger.Infrastructure.Reports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Api.Reports;

/// <summary>
/// Dashboard reports, all in CAD.
/// shopId: one of your shops, or leave it out to combine ALL your shops.
/// from / to: inclusive dates (yyyy-MM-dd). Default: the last 12 months, from the 1st of the month 11 months ago to today.
/// </summary>
[ApiController]
[Authorize]
[Route("api/reports")]
public sealed class ReportsController(MakerLedgerDbContext db, ReportService reports) : ControllerBase
{
    /// <summary>Totals: orders, units, revenue, fees (by type), materials, postage, profit and margin.</summary>
    [HttpGet("summary")]
    public Task<ActionResult<SummaryReport>> Summary(int? shopId, DateOnly? from, DateOnly? to, CancellationToken ct) =>
        RunAsync(shopId, from, to, (ids, f, t) => reports.GetSummaryAsync(ids, f, t, ct), ct);

    /// <summary>Revenue vs profit per day, week (Monday start) or month. Empty periods are included as zeros.</summary>
    [HttpGet("profit-over-time")]
    public Task<ActionResult<TimeSeriesReport>> ProfitOverTime(
        int? shopId, DateOnly? from, DateOnly? to, ReportGrouping groupBy = ReportGrouping.Month, CancellationToken ct = default) =>
        RunAsync(shopId, from, to, (ids, f, t) => reports.GetProfitOverTimeAsync(ids, f, t, groupBy, ct), ct);

    /// <summary>Every product ranked by margin, best first, plus the best and worst five.</summary>
    [HttpGet("products")]
    public Task<ActionResult<ProductMarginReport>> Products(int? shopId, DateOnly? from, DateOnly? to, CancellationToken ct) =>
        RunAsync(shopId, from, to, (ids, f, t) => reports.GetProductMarginsAsync(ids, f, t, ct), ct);

    private async Task<ActionResult<T>> RunAsync<T>(
        int? shopId, DateOnly? from, DateOnly? to, Func<IReadOnlyList<int>, DateOnly, DateOnly, Task<T>> build, CancellationToken ct)
    {
        var owned = db.Shops.Where(s => s.OwnerId == User.GetUserId());
        if (shopId is not null)
        {
            owned = owned.Where(s => s.Id == shopId);
        }

        var shopIds = await owned.Select(s => s.Id).ToListAsync(ct);
        if (shopId is not null && shopIds.Count == 0)
        {
            return NotFound(); // not yours, or doesn't exist: same answer
        }

        var end = to ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var start = from ?? new DateOnly(end.Year, end.Month, 1).AddMonths(-11);

        try
        {
            return await build(shopIds, start, end);
        }
        catch (InvalidReportRequestException ex)
        {
            return BadRequest(new ValidationProblemDetails { Title = "Invalid report request", Detail = ex.Message, Status = StatusCodes.Status400BadRequest });
        }
    }
}
