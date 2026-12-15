using MakerLedger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;

namespace MakerLedger.Api.Auth;

/// <summary>Everything about logging in, in one place.</summary>
public static class AuthSetup
{
    public const string CookieName = "MakerLedger.Auth";

    public static IServiceCollection AddMakerLedgerAuth(this IServiceCollection services, IHostEnvironment environment)
    {
        services.AddAuthorization();

        // Identity = user accounts, password hashing, lockout. "ApiEndpoints" = ready-made JSON endpoints
        // (/register, /login, ...) instead of HTML pages, which suits an Angular front end.
        services.AddIdentityApiEndpoints<IdentityUser>(options =>
            {
                options.User.RequireUniqueEmail = true;

                options.Password.RequiredLength = 10;          // length beats complexity rules
                options.Password.RequireNonAlphanumeric = false;

                // 5 wrong passwords lock the account for 15 minutes: stops password guessing.
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;
            })
            .AddEntityFrameworkStores<MakerLedgerDbContext>();

        // The login cookie. The browser stores it and sends it with every request automatically.
        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = CookieName;
            options.Cookie.HttpOnly = true;                  // JavaScript can't read it, so an XSS bug can't steal it
            options.Cookie.SameSite = SameSiteMode.Strict;   // not sent on requests from other sites (CSRF protection)
            options.Cookie.SecurePolicy = environment.IsDevelopment()
                ? CookieSecurePolicy.SameAsRequest           // allows http://localhost while developing
                : CookieSecurePolicy.Always;                 // HTTPS only everywhere else
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;

            // This is an API: answer 401/403 instead of redirecting to an HTML login page.
            options.Events = new CookieAuthenticationEvents
            {
                OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                },
                OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                },
            };
        });

        return services;
    }

    /// <summary>
    /// POST /api/auth/register, POST /api/auth/login?useCookies=true, GET /api/auth/manage/info, ...
    /// plus our own POST /api/auth/logout (Identity doesn't include one).
    /// </summary>
    public static IEndpointRouteBuilder MapMakerLedgerAuth(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").WithTags("Auth");

        auth.MapIdentityApi<IdentityUser>();

        auth.MapPost("/logout", async (SignInManager<IdentityUser> signInManager) =>
            {
                await signInManager.SignOutAsync();
                return Results.NoContent();
            })
            .RequireAuthorization();

        return app;
    }
}
