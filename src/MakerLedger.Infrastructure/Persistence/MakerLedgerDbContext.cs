using MakerLedger.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Infrastructure.Persistence;

/// <summary>
/// The bridge between C# objects and SQL Server tables. Each DbSet becomes a table.
/// The detailed rules (column sizes, indexes, relationships) live in the Configurations folder.
/// </summary>
public class MakerLedgerDbContext(DbContextOptions<MakerLedgerDbContext> options) : DbContext(options)
{
    public DbSet<Shop> Shops => Set<Shop>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Material> Materials => Set<Material>();
    public DbSet<ProductMaterial> ProductMaterials => Set<ProductMaterial>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        // Picks up every IEntityTypeConfiguration<T> class in this project.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MakerLedgerDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        // Money: decimal(18,2) everywhere by default. Never float/double: 0.1 + 0.2 must equal 0.3 exactly.
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
    }
}
