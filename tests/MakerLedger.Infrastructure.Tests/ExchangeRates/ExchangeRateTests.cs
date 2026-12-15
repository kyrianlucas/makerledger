using System.Net;
using System.Text;
using MakerLedger.Core.Fees;
using MakerLedger.Infrastructure.ExchangeRates;
using MakerLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Infrastructure.Tests.ExchangeRates;

/// <summary>Uses a fake HTTP handler that answers like the Bank of Canada, so tests never touch the internet.</summary>
public class ExchangeRateTests
{
    // Real response shape from the Valet API (values shortened). Fri 2026-12-11 is the last business day before the weekend.
    private const string ValetJson = """
        {
          "seriesDetail": { "FXUSDCAD": { "label": "USD/CAD" } },
          "observations": [
            { "d": "2026-12-10", "FXUSDCAD": { "v": "1.4378" } },
            { "d": "2026-12-11", "FXUSDCAD": { "v": "1.4371" } }
          ]
        }
        """;

    private sealed class FakeBankHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public Uri? LastUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            LastUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static (CachedExchangeRateProvider Provider, FakeBankHandler Handler, MakerLedgerDbContext Db) Create(
        HttpStatusCode status = HttpStatusCode.OK, string body = ValetJson)
    {
        var handler = new FakeBankHandler(status, body);
        var client = new BankOfCanadaClient(new HttpClient(handler) { BaseAddress = new Uri(BankOfCanadaClient.BaseAddress) });
        var db = new MakerLedgerDbContext(new DbContextOptionsBuilder<MakerLedgerDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        return (new CachedExchangeRateProvider(db, client), handler, db);
    }

    [Fact]
    public async Task Client_ParsesTheValetResponse_AndAsksForTheRightSeries()
    {
        var handler = new FakeBankHandler(HttpStatusCode.OK, ValetJson);
        var client = new BankOfCanadaClient(new HttpClient(handler) { BaseAddress = new Uri(BankOfCanadaClient.BaseAddress) });

        var rates = await client.GetDailyRatesAsync("usd", new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 13));

        Assert.Equal([(new DateOnly(2026, 12, 10), 1.4378m), (new DateOnly(2026, 12, 11), 1.4371m)], rates);
        Assert.Contains("observations/FXUSDCAD/json?start_date=2026-12-03&end_date=2026-12-13", handler.LastUri!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Client_UnknownCurrency_ReturnsNothing()
    {
        var handler = new FakeBankHandler(HttpStatusCode.NotFound, "");
        var client = new BankOfCanadaClient(new HttpClient(handler) { BaseAddress = new Uri(BankOfCanadaClient.BaseAddress) });

        Assert.Empty(await client.GetDailyRatesAsync("XYZ", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 11)));
    }

    [Fact]
    public async Task Cad_IsAlwaysOne_WithoutAskingTheBank()
    {
        var (provider, handler, _) = Create();

        Assert.Equal(1m, await provider.GetRateToCadAsync("cad", new DateOnly(2026, 12, 11)));
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task Weekend_UsesTheLastBusinessDay()
    {
        var (provider, _, _) = Create();

        var saturday = new DateOnly(2026, 12, 12);

        Assert.Equal(1.4371m, await provider.GetRateToCadAsync("USD", saturday)); // Friday's rate
    }

    [Fact]
    public async Task SecondLookup_ComesFromTheDatabase_NotTheBank()
    {
        var (provider, handler, db) = Create();

        await provider.GetRateToCadAsync("USD", new DateOnly(2026, 12, 11));
        await provider.GetRateToCadAsync("USD", new DateOnly(2026, 12, 10));

        Assert.Equal(1, handler.Calls);
        Assert.Equal(2, await db.ExchangeRates.CountAsync());
    }

    [Fact]
    public async Task NoRateAvailable_ThrowsAClearError()
    {
        var (provider, _, _) = Create(HttpStatusCode.NotFound, "");

        var error = await Assert.ThrowsAsync<ExchangeRateUnavailableException>(
            () => provider.GetRateToCadAsync("XYZ", new DateOnly(2026, 12, 11)));
        Assert.Contains("XYZ", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BankDown_ThrowsAClearError()
    {
        var (provider, _, _) = Create(HttpStatusCode.ServiceUnavailable, "");

        await Assert.ThrowsAsync<ExchangeRateUnavailableException>(
            () => provider.GetRateToCadAsync("USD", new DateOnly(2026, 12, 11)));
    }
}
