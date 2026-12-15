using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MakerLedger.Infrastructure.Health;

/// <summary>
/// Answers one question: "can the API open a connection to SQL Server and run SELECT 1?"
/// Used by GET /health/db so you can tell instantly whether Docker + the connection string are set up right.
/// </summary>
public sealed class SqlServerHealthCheck(IConfiguration configuration) : IHealthCheck
{
    public const string ConnectionStringName = "DefaultConnection";

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return HealthCheckResult.Unhealthy(
                $"Connection string '{ConnectionStringName}' is not configured. See README: set it with dotnet user-secrets.");
        }

        try
        {
            // Check the *server*, not our database: the MakerLedger database only exists after the
            // EF Core migrations run (Phase 1), but every SQL Server has the built-in "master" database.
            var serverOnly = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" };

            await using var connection = new SqlConnection(serverOnly.ConnectionString);
            await connection.OpenAsync(cancellationToken);

            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1";
            await command.ExecuteScalarAsync(cancellationToken);

            return HealthCheckResult.Healthy("SQL Server is reachable.");
        }
        catch (SqlException ex)
        {
            // Never echo the connection string (it contains the password); the error message is enough.
            return HealthCheckResult.Unhealthy("Could not connect to SQL Server.", ex);
        }
    }
}
