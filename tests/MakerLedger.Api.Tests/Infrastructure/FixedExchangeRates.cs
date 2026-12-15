using MakerLedger.Core.Fees;

namespace MakerLedger.Api.Tests.Infrastructure;

/// <summary>Stand-in for the Bank of Canada in API tests: always 1 USD = 1.38 CAD, so results never depend on the internet.</summary>
public sealed class FixedExchangeRates : IExchangeRateProvider
{
    public const decimal UsdToCad = 1.38m;

    public Task<decimal> GetRateToCadAsync(string currencyCode, DateOnly onDate, CancellationToken cancellationToken = default) =>
        currencyCode.ToUpperInvariant() switch
        {
            "CAD" => Task.FromResult(1m),
            "USD" => Task.FromResult(UsdToCad),
            _ => throw new ExchangeRateUnavailableException($"No test rate for {currencyCode}."),
        };
}
