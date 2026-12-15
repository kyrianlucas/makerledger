namespace MakerLedger.Core.Fees;

/// <summary>
/// "How many CAD was 1 unit of this currency worth on this date?"
/// An interface, so Core doesn't care WHERE rates come from (Bank of Canada today; a fake in tests).
/// </summary>
public interface IExchangeRateProvider
{
    /// <exception cref="ExchangeRateUnavailableException">No rate could be found for that currency and date.</exception>
    Task<decimal> GetRateToCadAsync(string currencyCode, DateOnly onDate, CancellationToken cancellationToken = default);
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
