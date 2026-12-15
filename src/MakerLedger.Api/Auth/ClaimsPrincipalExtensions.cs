using System.Security.Claims;

namespace MakerLedger.Api.Auth;

public static class ClaimsPrincipalExtensions
{
    /// <summary>
    /// The logged-in user's id, read from the login cookie. Only call it in [Authorize] endpoints,
    /// where ASP.NET Core has already rejected anonymous requests.
    /// </summary>
    public static string GetUserId(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("No user id claim. Is the endpoint missing [Authorize]?");
}
