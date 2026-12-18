using MakerLedger.Core.Fees;
using MakerLedger.Infrastructure.ExchangeRates;
using MakerLedger.Infrastructure.Health;
using MakerLedger.Infrastructure.Importing;
using MakerLedger.Infrastructure.Inventory;
using MakerLedger.Infrastructure.Persistence;
using MakerLedger.Infrastructure.Reports;
using MakerLedger.Infrastructure.Profit;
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
    public const string FeeDefaultsSection = "EtsyFeeDefaults";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(SqlServerHealthCheck.ConnectionStringName);

        services.AddDbContext<MakerLedgerDbContext>(options =>
            options.UseSqlServer(connectionString, sql =>
                // Retries a few times if SQL Server is briefly unavailable (e.g. the Docker container is still starting).
                sql.EnableRetryOnFailure(maxRetryCount: 3)));

        // Default Etsy fee rates come from appsettings.json, so a fee change doesn't need a code change.
        // ValidateOnStart: the app refuses to start if someone types 6.5 instead of 0.065.
        services.AddOptions<FeeRates>()
            .Bind(configuration.GetSection(FeeDefaultsSection))
            .Validate(rates => rates.Validate().Count == 0, $"'{FeeDefaultsSection}' in appsettings.json has invalid rates (use fractions: 0.065 = 6.5%).")
            .ValidateOnStart();

        services.AddHttpClient<BankOfCanadaClient>(http =>
        {
            http.BaseAddress = new Uri(BankOfCanadaClient.BaseAddress);
            http.Timeout = TimeSpan.FromSeconds(10);
        });
        services.AddScoped<IExchangeRateProvider, CachedExchangeRateProvider>();
        services.AddScoped<ProfitService>();
        services.AddScoped<InventoryService>();
        services.AddScoped<ReportService>();
        services.AddScoped<OrderImporter>();

        return services;
    }
}
