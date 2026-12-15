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
