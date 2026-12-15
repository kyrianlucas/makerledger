using System.Net.Http.Json;

namespace MakerLedger.Api.Tests.Infrastructure;

/// <summary>Helpers to create fresh users, so tests never depend on each other.</summary>
public static class TestUsers
{
    public const string Password = "Correct-Horse-42"; // test-only password for throwaway users in a throwaway database

    public static string NewEmail() => $"user-{Guid.NewGuid():N}@makerledger.test";

    /// <summary>Registers a brand-new user and returns a client that is logged in as them (cookie login).</summary>
    public static async Task<HttpClient> LoggedInClientAsync(SqlServerApiFactory factory, string? email = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        email ??= NewEmail();

        var client = factory.CreateBrowserLikeClient();

        var register = await client.PostAsJsonAsync("/api/auth/register", new { email, password = Password });
        register.EnsureSuccessStatusCode();

        var login = await client.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email, password = Password });
        login.EnsureSuccessStatusCode();

        return client;
    }
}
