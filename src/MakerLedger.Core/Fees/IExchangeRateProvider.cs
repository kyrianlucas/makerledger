namespace MakerLedger.Core.Fees;

/// <summary>
/// "How many CAD was 1 unit of this currency worth on this date?"
/// An interface, so Core doesn't care WHERE rates come from (Bank of Canada today; a fake in tests).
/// </summary>
public interface IExchangeRateProvider
{
    /// <exception cref="ExchangeRateUnavailableException">No rate could be found for that currency and date.</exception>
    Task<decimal> GetRateToCadAsync(string currencyCode, DateOnly onDate, CancellationToken cancellationToken = default);

    /// <summary>
    /// The rate for EVERY calendar day from <paramref name="fromDate"/> to <paramref name="toDate"/>, for reports.
    /// Asks the source at most once for the whole range (not once per order). Days with no rate are left out
    /// (e.g. the Bank of Canada can't be reached), so the caller can report them instead of failing.
    /// </summary>
    Task<IReadOnlyDictionary<DateOnly, decimal>> GetDailyRatesToCadAsync(
        string currencyCode, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default);
}

public sealed class ExchangeRateUnavailableException : Exception
{
    public ExchangeRateUnavailableException()
    {
    }

    public ExchangeRateUnavailableException(string message) : base(message)
    {
    }

    public ExchangeRateUnavailableException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
