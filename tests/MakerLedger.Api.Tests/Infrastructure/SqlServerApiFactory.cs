using MakerLedger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.MsSql;

namespace MakerLedger.Api.Tests.Infrastructure;

/// <summary>
/// Starts the API against a REAL, throwaway SQL Server running in Docker (via Testcontainers).
/// Real SQL Server means unique indexes, cascades and check constraints behave exactly as in production.
/// One container is shared by all tests in the "SqlServer" collection, then deleted at the end.
/// Needs Docker: Docker Desktop locally; GitHub's Ubuntu runners have it built in.
/// </summary>
public sealed class SqlServerApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MsSqlContainer _sqlServer = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    private string ConnectionString =>
        new SqlConnectionStringBuilder(_sqlServer.GetConnectionString()) { InitialCatalog = "MakerLedgerTests" }.ConnectionString;

    public async Task InitializeAsync()
    {
        await _sqlServer.StartAsync();

        // Build the schema with the same migrations the real app uses.
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MakerLedgerDbContext>().Database.MigrateAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _sqlServer.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection", ConnectionString);
    }

    /// <summary>A client that keeps cookies (like a browser) and uses HTTPS, because the login cookie is HTTPS-only.</summary>
    public HttpClient CreateBrowserLikeClient() =>
        CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = false,
        });
}

[CollectionDefinition(Name)]
public sealed class SqlServerTestGroup : ICollectionFixture<SqlServerApiFactory>
{
    public const string Name = "SqlServer";
}
