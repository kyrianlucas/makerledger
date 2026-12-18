using MakerLedger.Core.Fees;

namespace MakerLedger.Api.Tests.Infrastructure;

/// <summary>Stand-in for the Bank of Canada in API tests: always 1 USD = 1.38 CAD, so results never depend on the internet.</summary>
public sealed class FixedExchangeRates : IExchangeRateProvider
{
    public const decimal UsdToCad = 1.38m;

    public Task<decimal> GetRateToCadAsync(string currencyCode, DateOnly onDate, CancellationToken cancellationToken = default) =>
        Task.FromResult(Rate(currencyCode) ?? throw new ExchangeRateUnavailableException($"No test rate for {currencyCode}."));

    public Task<IReadOnlyDictionary<DateOnly, decimal>> GetDailyRatesToCadAsync(
        string currencyCode, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default)
    {
        var rate = Rate(currencyCode);
        IReadOnlyDictionary<DateOnly, decimal> days = rate is null
            ? new Dictionary<DateOnly, decimal>()
            : Enumerable.Range(0, toDate.DayNumber - fromDate.DayNumber + 1).ToDictionary(i => fromDate.AddDays(i), _ => rate.Value);
        return Task.FromResult(days);
    }

    private static decimal? Rate(string currencyCode) => currencyCode.ToUpperInvariant() switch
    {
        "CAD" => 1m,
        "USD" => UsdToCad,
        _ => null,
    };
}
