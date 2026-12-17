using MakerLedger.Core.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Infrastructure.Persistence;

/// <summary>
/// The bridge between C# objects and SQL Server tables. Each DbSet becomes a table.
/// The detailed rules (column sizes, indexes, relationships) live in the Configurations folder.
/// Inheriting IdentityDbContext adds the login tables (AspNetUsers, AspNetRoles, ...).
/// </summary>
public class MakerLedgerDbContext(DbContextOptions<MakerLedgerDbContext> options)
    : IdentityDbContext<IdentityUser>(options)
{
    public DbSet<Shop> Shops => Set<Shop>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Material> Materials => Set<Material>();
    public DbSet<ProductMaterial> ProductMaterials => Set<ProductMaterial>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<FeeSchedule> FeeSchedules => Set<FeeSchedule>();
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Must run first: sets up the Identity tables.
        base.OnModelCreating(builder);

        // Picks up every IEntityTypeConfiguration<T> class in this project.
        builder.ApplyConfigurationsFromAssembly(typeof(MakerLedgerDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        // Money: decimal(18,2) everywhere by default. Never float/double: 0.1 + 0.2 must equal 0.3 exactly.
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
    }
}
