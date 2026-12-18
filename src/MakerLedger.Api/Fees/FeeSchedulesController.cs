using System.ComponentModel.DataAnnotations;
using MakerLedger.Api.Auth;
using MakerLedger.Api.Shops;
using MakerLedger.Core.Entities;
using MakerLedger.Core.Fees;
using MakerLedger.Infrastructure.Persistence;
using MakerLedger.Infrastructure.Profit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MakerLedger.Api.Live;

namespace MakerLedger.Api.Fees;

public sealed record FeeScheduleDto(int Id, DateOnly EffectiveFrom, FeeRates Rates, string? Note);

public sealed record SaveFeeScheduleRequest(
    DateOnly EffectiveFrom,
    [Required] FeeRates Rates,
    [StringLength(500)] string? Note);

/// <summary>
/// A shop's fee rates over time. When Etsy changes a fee, add a schedule that starts on the change date:
/// older orders keep their old rates, newer ones use the new rates.
/// </summary>
[ApiController]
[Authorize]
[LiveUpdates(LiveArea.Fees)]
public sealed class FeeSchedulesController(MakerLedgerDbContext db, ProfitService profit, IOptions<FeeRates> defaults) : ControllerBase
{
    /// <summary>The app-wide default rates (from appsettings.json), used by shops with no schedule.</summary>
    [HttpGet("api/fee-defaults")]
    public FeeRates GetDefaults() => defaults.Value;

    [HttpGet("api/shops/{shopId:int}/fee-schedules")]
    public async Task<ActionResult<IReadOnlyList<FeeScheduleDto>>> GetAll(int shopId, CancellationToken ct)
    {
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();

        var schedules = await db.FeeSchedules.AsNoTracking()
            .Where(f => f.ShopId == shopId)
            .OrderByDescending(f => f.EffectiveFrom)
            .ToListAsync(ct);

        return schedules.Select(ToDto).ToList();
    }

    /// <summary>The rates that apply to an order on this date (today if no date is given).</summary>
    [HttpGet("api/shops/{shopId:int}/fee-schedules/effective")]
    public async Task<ActionResult<FeeRates>> GetEffective(int shopId, [FromQuery] DateOnly? date, CancellationToken ct)
    {
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();

        return await profit.GetRatesAsync(shopId, date ?? DateOnly.FromDateTime(DateTime.UtcNow), ct);
    }

    [HttpPost("api/shops/{shopId:int}/fee-schedules")]
    public async Task<ActionResult<FeeScheduleDto>> Create(int shopId, SaveFeeScheduleRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();
        if (RatesProblem(request.Rates) is { } problem) return problem;

        if (await db.FeeSchedules.AnyAsync(f => f.ShopId == shopId && f.EffectiveFrom == request.EffectiveFrom, ct))
        {
            return Conflict(new ProblemDetails { Title = $"This shop already has a schedule starting {request.EffectiveFrom:yyyy-MM-dd}. Edit that one instead." });
        }

        var schedule = new FeeSchedule { ShopId = shopId, EffectiveFrom = request.EffectiveFrom, Note = request.Note };
        schedule.SetRates(request.Rates);
        db.FeeSchedules.Add(schedule);
        await db.SaveChangesAsync(ct);

        return Created($"/api/shops/{shopId}/fee-schedules", ToDto(schedule));
    }

    [HttpPut("api/shops/{shopId:int}/fee-schedules/{id:int}")]
    public async Task<ActionResult<FeeScheduleDto>> Update(int shopId, int id, SaveFeeScheduleRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();
        if (RatesProblem(request.Rates) is { } problem) return problem;

        var schedule = await db.FeeSchedules.SingleOrDefaultAsync(f => f.Id == id && f.ShopId == shopId, ct);
        if (schedule is null) return NotFound();

        if (await db.FeeSchedules.AnyAsync(f => f.ShopId == shopId && f.Id != id && f.EffectiveFrom == request.EffectiveFrom, ct))
        {
            return Conflict(new ProblemDetails { Title = $"Another schedule already starts {request.EffectiveFrom:yyyy-MM-dd}." });
        }

        schedule.EffectiveFrom = request.EffectiveFrom;
        schedule.Note = request.Note;
        schedule.SetRates(request.Rates);
        await db.SaveChangesAsync(ct);

        return ToDto(schedule);
    }

    [HttpDelete("api/shops/{shopId:int}/fee-schedules/{id:int}")]
    public async Task<IActionResult> Delete(int shopId, int id, CancellationToken ct)
    {
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();

        var deleted = await db.FeeSchedules.Where(f => f.Id == id && f.ShopId == shopId).ExecuteDeleteAsync(ct);
        return deleted == 0 ? NotFound() : NoContent();
    }

    private static FeeScheduleDto ToDto(FeeSchedule f) => new(f.Id, f.EffectiveFrom, f.ToRates(), f.Note);

    private ActionResult? RatesProblem(FeeRates rates)
    {
        var problems = rates.Validate();
        if (problems.Count == 0) return null;

        foreach (var p in problems)
        {
            ModelState.AddModelError(nameof(SaveFeeScheduleRequest.Rates), p);
        }

        return ValidationProblem(ModelState);
    }
}
