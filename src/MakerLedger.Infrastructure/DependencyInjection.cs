using MakerLedger.Infrastructure.Health;
using MakerLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MakerLedger.Infrastructure;

/// <summary>
/// One place that registers everything Infrastructure provides, so Program.cs stays short:
/// builder.Services.AddInfrastructure(builder.Configuration);
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(SqlServerHealthCheck.ConnectionStringName);

        services.AddDbContext<MakerLedgerDbContext>(options =>
            options.UseSqlServer(connectionString, sql =>
                // Retries a few times if SQL Server is briefly unavailable (e.g. the Docker container is still starting).
                sql.EnableRetryOnFailure(maxRetryCount: 3)));

        return services;
    }
}
