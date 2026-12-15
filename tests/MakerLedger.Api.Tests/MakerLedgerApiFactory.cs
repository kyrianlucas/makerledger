using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MakerLedger.Api.Tests;

/// <summary>
/// Starts the API for tests in a "Testing" environment. Because it isn't "Development":
/// - your user-secrets (real connection string) are NOT loaded, and
/// - the startup migration + demo seeding does NOT run.
/// So tests never touch your local database and behave the same on your PC and in GitHub Actions.
/// </summary>
public class MakerLedgerApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment("Testing");
    }
}
