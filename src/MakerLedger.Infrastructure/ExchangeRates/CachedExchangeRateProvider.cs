using MakerLedger.Core.Entities;
using MakerLedger.Core.Fees;
using MakerLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Infrastructure.ExchangeRates;

/// <summary>
/// Finds the CAD exchange rate for a date:
///   1. CAD orders need no conversion (rate 1).
///   2. Look in our own ExchangeRates table first (fast, and old orders always get the same rate).
///   3. Otherwise ask the Bank of Canada for the last couple of weeks, save what it returns, and use it.
/// "The rate for a Saturday" = the most recent business day on or before it (up to 10 days back).
/// </summary>
public sealed class CachedExchangeRateProvider(MakerLedgerDbContext db, BankOfCanadaClient bankOfCanada) : IExchangeRateProvider
{
    private const int LookBackDays = 10;
    private const string BankOfCanadaSource = "BankOfCanada";

    public async Task<decimal> GetRateToCadAsync(string currencyCode, DateOnly onDate, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currencyCode);
        var currency = currencyCode.Trim().ToUpperInvariant();

        if (currency == ReportingCurrency.Code)
        {
            return 1m;
        }

        var cached = await FindStoredRateAsync(currency, onDate, cancellationToken);
        if (cached is decimal stored)
        {
            return stored;
        }

        IReadOnlyList<(DateOnly Date, decimal RateToCad)> fetched;
        try
        {
            fetched = await bankOfCanada.GetDailyRatesAsync(currency, onDate.AddDays(-LookBackDays), onDate, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new ExchangeRateUnavailableException($"Couldn't reach the Bank of Canada for a {currency} rate on {onDate:yyyy-MM-dd}.", ex);
        }

        await SaveNewRatesAsync(currency, fetched, cancellationToken);

        return await FindStoredRateAsync(currency, onDate, cancellationToken)
               ?? throw new ExchangeRateUnavailableException(
                   $"The Bank of Canada has no {currency} to CAD rate on or in the {LookBackDays} days before {onDate:yyyy-MM-dd}.");
    }

    public async Task<IReadOnlyDictionary<DateOnly, decimal>> GetDailyRatesToCadAsync(
        string currencyCode, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currencyCode);
        var currency = currencyCode.Trim().ToUpperInvariant();
        var (from, to) = (fromDate, toDate);
        var days = Enumerable.Range(0, Math.Max(0, to.DayNumber - from.DayNumber + 1)).Select(from.AddDays).ToList();

        if (currency == ReportingCurrency.Code)
        {
            return days.ToDictionary(d => d, _ => 1m);
        }

        var result = await FillFromStoredAsync(currency, from, to, days, cancellationToken);

        // Only days up to today can have a published rate: don't call the bank again for future days.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (days.Any(d => d <= today && !result.ContainsKey(d)))
        {
            try
            {
                var fetched = await bankOfCanada.GetDailyRatesAsync(currency, from.AddDays(-LookBackDays), to, cancellationToken);
                await SaveNewRatesAsync(currency, fetched, cancellationToken);
                result = await FillFromStoredAsync(currency, from, to, days, cancellationToken);
            }
            catch (HttpRequestException)
            {
                // Bank unreachable: return what we have; the report lists the orders it couldn't value.
            }
        }

        return result;
    }

    /// <summary>Each day gets the latest stored rate on or before it, at most LookBackDays old (weekends use Friday's).</summary>
    private async Task<Dictionary<DateOnly, decimal>> FillFromStoredAsync(
        string currency, DateOnly from, DateOnly to, List<DateOnly> days, CancellationToken ct)
    {
        var stored = await db.ExchangeRates
            .Where(r => r.CurrencyCode == currency && r.Date >= from.AddDays(-LookBackDays) && r.Date <= to)
            .OrderBy(r => r.Date)
            .Select(r => new { r.Date, r.RateToCad })
            .ToListAsync(ct);

        var result = new Dictionary<DateOnly, decimal>();
        var next = 0;
        (DateOnly Date, decimal Rate)? latest = null;
        foreach (var day in days)
        {
            while (next < stored.Count && stored[next].Date <= day)
            {
                latest = (stored[next].Date, stored[next].RateToCad);
                next++;
            }

            if (latest is { } l && day.DayNumber - l.Date.DayNumber <= LookBackDays)
            {
                result[day] = l.Rate;
            }
        }

        return result;
    }

    private Task<decimal?> FindStoredRateAsync(string currency, DateOnly date, CancellationToken ct) =>
        db.ExchangeRates
            .Where(r => r.CurrencyCode == currency && r.Date <= date && r.Date >= date.AddDays(-LookBackDays))
            .OrderByDescending(r => r.Date)
            .Select(r => (decimal?)r.RateToCad)
            .FirstOrDefaultAsync(ct);

    private async Task SaveNewRatesAsync(string currency, IReadOnlyList<(DateOnly Date, decimal RateToCad)> rates, CancellationToken ct)
    {
        if (rates.Count == 0)
        {
            return;
        }

        var dates = rates.Select(r => r.Date).ToList();
        var alreadyStored = await db.ExchangeRates
            .Where(r => r.CurrencyCode == currency && dates.Contains(r.Date))
            .Select(r => r.Date)
            .ToListAsync(ct);

        foreach (var (rateDate, rateToCad) in rates.Where(r => !alreadyStored.Contains(r.Date)))
        {
            db.ExchangeRates.Add(new ExchangeRate { CurrencyCode = currency, Date = rateDate, RateToCad = rateToCad, Source = BankOfCanadaSource });
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Another request saved the same rates at the same moment (unique index). Their copy is identical: fine.
            db.ChangeTracker.Clear();
        }
    }
}
