namespace MakerLedger.Core.Entities;

/// <summary>
/// "On this date, 1 unit of this currency = RateToCad Canadian dollars." Shared by all users.
/// Fetched from the Bank of Canada once, then kept, so old orders always use the same rate.
/// </summary>
public class ExchangeRate
{
    public int Id { get; set; }

    public required string CurrencyCode { get; set; }

    /// <summary>The date the Bank of Canada published this rate (business days only).</summary>
    public DateOnly Date { get; set; }

    public decimal RateToCad { get; set; }

    public required string Source { get; set; }
}
