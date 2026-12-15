using System.Net;

namespace MakerLedger.Api.Tests;

/// <summary>
/// Integration tests: these start the real API in memory and send real HTTP requests to it.
/// They don't need Docker, so they also run in GitHub Actions.
/// </summary>
public class HealthEndpointTests(MakerLedgerApiFactory factory) : IClassFixture<MakerLedgerApiFactory>
{
    [Fact]
    public async Task Health_ReturnsOkAndHealthy()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task HealthDb_WithoutConnectionString_ReportsUnhealthy()
    {
        // The Testing environment has no connection string configured, so the check must say Unhealthy.
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health/db", UriKind.Relative));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync());
    }
}
