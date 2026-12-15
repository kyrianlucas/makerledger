using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MakerLedger.Infrastructure.ExchangeRates;

/// <summary>
/// Reads daily exchange rates from the Bank of Canada "Valet" API: free, official, no API key.
/// Example: GET https://www.bankofcanada.ca/valet/observations/FXUSDCAD/json?start_date=2026-12-01&amp;end_date=2026-12-10
/// The bank publishes on business days only, so weekends and holidays have no rate.
/// </summary>
public sealed class BankOfCanadaClient(HttpClient http)
{
    public const string BaseAddress = "https://www.bankofcanada.ca/valet/";

    /// <summary>Returns (date, CAD per 1 unit) for every business day in the range. Empty if the bank doesn't publish that currency.</summary>
    public async Task<IReadOnlyList<(DateOnly Date, decimal RateToCad)>> GetDailyRatesAsync(
        string currencyCode, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currencyCode);
        var series = $"FX{currencyCode.ToUpperInvariant()}CAD";
        var url = new Uri($"observations/{series}/json?start_date={from:yyyy-MM-dd}&end_date={to:yyyy-MM-dd}", UriKind.Relative);

        using var response = await http.GetAsync(url, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return []; // the bank doesn't publish this currency
        }

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<ValetResponse>(cancellationToken)
                   ?? throw new InvalidOperationException("Empty response from the Bank of Canada.");

        var rates = new List<(DateOnly, decimal)>();
        foreach (var observation in body.Observations)
        {
            // Each observation looks like: { "d": "2026-12-04", "FXUSDCAD": { "v": "1.4213" } }
            if (observation.Values.TryGetValue(series, out var cell)
                && cell.TryGetProperty("v", out var value)
                && decimal.TryParse(value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var rate)
                && DateOnly.TryParseExact(observation.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                rates.Add((date, rate));
            }
        }

        return rates;
    }

    private sealed class ValetResponse
    {
        [JsonPropertyName("observations")]
        public List<Observation> Observations { get; set; } = [];
    }

    private sealed class Observation
    {
        [JsonPropertyName("d")]
        public string Date { get; set; } = "";

        /// <summary>Catches the series columns, e.g. "FXUSDCAD", whose name depends on the currency.</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement> Values { get; set; } = [];
    }
}
