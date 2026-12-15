using MakerLedger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Api.Development;

/// <summary>
/// Runs once at startup, in Development only:
/// 1. creates/upgrades the database (EF Core migrations),
/// 2. creates a demo user, if you've put a demo password in user-secrets,
/// 3. gives that user two demo shops.
/// In production, migrations are a deliberate deployment step instead.
/// </summary>
public static partial class DevelopmentSetup
{
    public const string DemoUserEmail = "demo@makerledger.test";
    public const string DemoPasswordKey = "Seed:DemoUserPassword";

    public static async Task RunAsync(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(DevelopmentSetup));

        var db = services.GetRequiredService<MakerLedgerDbContext>();
        await db.Database.MigrateAsync();

        var demoPassword = app.Configuration[DemoPasswordKey];
        if (string.IsNullOrWhiteSpace(demoPassword))
        {
            LogNoDemoPassword(logger, DemoPasswordKey);
            return;
        }

        var userManager = services.GetRequiredService<UserManager<IdentityUser>>();
        var demoUser = await userManager.FindByEmailAsync(DemoUserEmail);
        if (demoUser is null)
        {
            demoUser = new IdentityUser { UserName = DemoUserEmail, Email = DemoUserEmail, EmailConfirmed = true };
            var result = await userManager.CreateAsync(demoUser, demoPassword);
            if (!result.Succeeded)
            {
                LogDemoUserFailed(logger, string.Join("; ", result.Errors.Select(e => e.Description)));
                return;
            }
        }

        await DevDataSeeder.SeedAsync(db, demoUser.Id);
    }

    // Source-generated logging methods (fast, and the message text is checked at compile time).
    [LoggerMessage(Level = LogLevel.Warning, Message = "No demo user created: set '{Key}' with dotnet user-secrets (see README).")]
    private static partial void LogNoDemoPassword(ILogger logger, string key);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Demo user not created: {Errors}")]
    private static partial void LogDemoUserFailed(ILogger logger, string errors);
}
