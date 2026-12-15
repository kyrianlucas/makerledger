using System.Net;
using System.Net.Http.Json;
using MakerLedger.Api.Tests.Infrastructure;

namespace MakerLedger.Api.Tests.Auth;

[Collection(SqlServerTestGroup.Name)]
public class AuthTests(SqlServerApiFactory factory)
{
    [Fact]
    public async Task ProtectedEndpoint_WithoutLogin_Returns401NotRedirect()
    {
        using var client = factory.CreateBrowserLikeClient();

        var response = await client.GetAsync(new Uri("/api/shops", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Register_WithShortPassword_Returns400()
    {
        using var client = factory.CreateBrowserLikeClient();

        var response = await client.PostAsJsonAsync("/api/auth/register", new { email = TestUsers.NewEmail(), password = "Short1" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_SetsHttpOnlySecureStrictCookie()
    {
        using var client = factory.CreateBrowserLikeClient();
        var email = TestUsers.NewEmail();
        await client.PostAsJsonAsync("/api/auth/register", new { email, password = TestUsers.Password });

        var login = await client.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email, password = TestUsers.Password });

        var setCookie = Assert.Single(login.Headers.GetValues("Set-Cookie"), c => c.StartsWith("MakerLedger.Auth=", StringComparison.Ordinal));
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", setCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Logout_ThenProtectedEndpoint_Returns401()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("/api/shops", UriKind.Relative))).StatusCode);

        var logout = await client.PostAsync(new Uri("/api/auth/logout", UriKind.Relative), content: null);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(new Uri("/api/shops", UriKind.Relative))).StatusCode);
    }

    [Fact]
    public async Task FiveWrongPasswords_LockTheAccount_EvenForTheRightPassword()
    {
        var email = TestUsers.NewEmail();
        using var client = factory.CreateBrowserLikeClient();
        await client.PostAsJsonAsync("/api/auth/register", new { email, password = TestUsers.Password });

        for (var attempt = 0; attempt < 5; attempt++)
        {
            await client.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email, password = "Wrong-Password-1" });
        }

        var correct = await client.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email, password = TestUsers.Password });

        Assert.Equal(HttpStatusCode.Unauthorized, correct.StatusCode);
    }
}
