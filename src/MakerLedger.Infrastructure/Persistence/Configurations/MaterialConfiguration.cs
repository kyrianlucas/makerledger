using MakerLedger.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MakerLedger.Infrastructure.Persistence.Configurations;

internal sealed class MaterialConfiguration : IEntityTypeConfiguration<Material>
{
    public void Configure(EntityTypeBuilder<Material> builder)
    {
        builder.Property(m => m.Name).HasMaxLength(200);
        builder.Property(m => m.Unit).HasMaxLength(20);

        // Unit costs can be tiny (a bead costs $0.0375), so keep 4 decimal places here.
        builder.Property(m => m.UnitCostCad).HasPrecision(18, 4);
        builder.Property(m => m.StockQuantity).HasPrecision(18, 3);
        builder.Property(m => m.LowStockThreshold).HasPrecision(18, 3);

        builder.HasOne(m => m.Shop)
            .WithMany(s => s.Materials)
            .HasForeignKey(m => m.ShopId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(m => new { m.ShopId, m.Name }).IsUnique();

        builder.Property(m => m.RowVersion).IsRowVersion();

        builder.Ignore(m => m.IsLowStock);
    }
}
