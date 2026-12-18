using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MakerLedger.Api.Live;
using MakerLedger.Api.Shops;
using MakerLedger.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace MakerLedger.Api.Tests.Live;

/// <summary>
/// The live connection (SignalR) through the real pipeline: login cookie, hub, and the [LiveUpdates] filter.
/// Each test logs in a fresh user and opens a live connection like a browser tab would.
/// </summary>
[Collection(SqlServerTestGroup.Name)]
public class LiveUpdatesTests(SqlServerApiFactory factory)
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    /// <summary>A logged-in user with an open live connection that records every message it receives.</summary>
    private sealed class LiveUser(HttpClient client, HubConnection connection) : IAsyncDisposable
    {
        public HttpClient Client { get; } = client;
        public ConcurrentQueue<(string Event, JsonElement Payload)> Received { get; } = new();

        public async Task<JsonElement> WaitForAsync(string eventName, Func<JsonElement, bool>? match = null)
        {
            var deadline = DateTime.UtcNow + Patience;
            while (DateTime.UtcNow < deadline)
            {
                var hit = Received.FirstOrDefault(m => m.Event == eventName && (match is null || match(m.Payload)));
                if (hit.Event is not null) return hit.Payload;
                await Task.Delay(50);
            }

            throw new TimeoutException($"No '{eventName}' message arrived. Got: {string.Join(", ", Received.Select(m => m.Event))}");
        }

        public async ValueTask DisposeAsync()
        {
            await connection.DisposeAsync();
            Client.Dispose();
        }
    }

    private HubConnection Connect(string? cookie) =>
        new HubConnectionBuilder()
            .WithUrl(new Uri("https://localhost" + LiveHub.Path), options =>
            {
                // Talk to the in-memory test server instead of the network.
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
                if (cookie is not null) options.Headers["Cookie"] = cookie;
            })
            .Build();

    private async Task<LiveUser> LiveUserAsync()
    {
        // Log in without automatic cookie handling, so we can read the login cookie and give it to the live connection too.
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false, AllowAutoRedirect = false });
        var email = TestUsers.NewEmail();
        (await client.PostAsJsonAsync("/api/auth/register", new { email, password = TestUsers.Password })).EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email, password = TestUsers.Password });
        login.EnsureSuccessStatusCode();

        var cookie = string.Join("; ", login.Headers.GetValues("Set-Cookie").Select(c => c.Split(';')[0]));
        client.DefaultRequestHeaders.Add("Cookie", cookie);

        var connection = Connect(cookie);
        var user = new LiveUser(client, connection);
        connection.On<JsonElement>(LiveEvents.DataChanged, p => user.Received.Enqueue((LiveEvents.DataChanged, p)));
        connection.On<JsonElement>(LiveEvents.StockAlerts, p => user.Received.Enqueue((LiveEvents.StockAlerts, p)));
        await connection.StartAsync();
        return user;
    }

    private static async Task<int> CreateShopAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/shops", new { name = $"Shop {Guid.NewGuid():N}", currencyCode = "CAD" });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ShopDto>())!.Id;
    }

    private static async Task<int> CreateMaterialAsync(HttpClient client, int shopId)
    {
        var response = await client.PostAsJsonAsync($"/api/shops/{shopId}/materials",
            new { name = "Clasp", unit = "piece", unitCostCad = 1.15m, stockQuantity = 10m, lowStockThreshold = 5m });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    [Fact]
    public async Task Connecting_WithoutLoggingIn_IsRefused()
    {
        await using var connection = Connect(cookie: null);

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => connection.StartAsync());

        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
    }

    [Fact]
    public async Task SavingSomething_TellsTheUsersOpenTabs()
    {
        await using var user = await LiveUserAsync();

        var shopId = await CreateShopAsync(user.Client);
        await CreateMaterialAsync(user.Client, shopId);

        await user.WaitForAsync(LiveEvents.DataChanged, p => p.GetProperty("area").GetString() == "Shops");
        var materials = await user.WaitForAsync(LiveEvents.DataChanged, p => p.GetProperty("area").GetString() == "Materials");
        Assert.Equal(shopId, materials.GetProperty("shopId").GetInt32());
    }

    [Fact]
    public async Task AStockCountBelowTheThreshold_SendsAStockAlert()
    {
        await using var user = await LiveUserAsync();
        var shopId = await CreateShopAsync(user.Client);
        var claspId = await CreateMaterialAsync(user.Client, shopId);

        var count = await user.Client.PostAsJsonAsync($"/api/shops/{shopId}/materials/{claspId}/stock",
            new { kind = "Count", quantity = 2m, countedOn = (string?)null, note = (string?)null });
        count.EnsureSuccessStatusCode();

        var payload = await user.WaitForAsync(LiveEvents.StockAlerts);
        Assert.Equal(shopId, payload.GetProperty("shopId").GetInt32());
        var alert = Assert.Single(payload.GetProperty("alerts").EnumerateArray());
        Assert.Equal("Clasp", alert.GetProperty("name").GetString());
        Assert.Equal("Low", alert.GetProperty("level").GetString());
        Assert.Equal(2m, alert.GetProperty("quantity").GetDecimal());
    }

    [Fact]
    public async Task Messages_GoOnlyToTheUserWhoMadeTheChange()
    {
        await using var alice = await LiveUserAsync();
        await using var bob = await LiveUserAsync();

        var aliceShop = await CreateShopAsync(alice.Client);
        await alice.WaitForAsync(LiveEvents.DataChanged);

        // Bob trying Alice's shop fails (404), and a failed request must not send anything either.
        var sneaky = await bob.Client.PostAsJsonAsync($"/api/shops/{aliceShop}/materials",
            new { name = "x", unit = "piece", unitCostCad = 1m, stockQuantity = 1m, lowStockThreshold = (decimal?)null });
        Assert.Equal(HttpStatusCode.NotFound, sneaky.StatusCode);

        await Task.Delay(500);
        Assert.Empty(bob.Received);
        Assert.Single(alice.Received);
    }

    [Fact]
    public async Task ReadingData_SendsNothing()
    {
        await using var user = await LiveUserAsync();
        var shopId = await CreateShopAsync(user.Client);
        await user.WaitForAsync(LiveEvents.DataChanged);

        (await user.Client.GetAsync($"/api/shops/{shopId}/materials")).EnsureSuccessStatusCode();
        (await user.Client.GetAsync("/api/reports/summary")).EnsureSuccessStatusCode();

        await Task.Delay(500);
        Assert.Single(user.Received);
    }
}
