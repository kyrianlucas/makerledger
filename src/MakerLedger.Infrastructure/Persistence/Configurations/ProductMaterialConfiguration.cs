using MakerLedger.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MakerLedger.Infrastructure.Persistence.Configurations;

internal sealed class ProductMaterialConfiguration : IEntityTypeConfiguration<ProductMaterial>
{
    public void Configure(EntityTypeBuilder<ProductMaterial> builder)
    {
        // Composite key: a product lists each material at most once.
        builder.HasKey(pm => new { pm.ProductId, pm.MaterialId });

        builder.Property(pm => pm.QuantityPerUnit).HasPrecision(18, 3);

        builder.HasOne(pm => pm.Product)
            .WithMany(p => p.Materials)
            .HasForeignKey(pm => pm.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        // Restrict, not Cascade: SQL Server refuses two cascade paths from Shop to this table
        // (Shop -> Product -> here AND Shop -> Material -> here). It's also safer:
        // you can't delete a material that a product still uses.
        builder.HasOne(pm => pm.Material)
            .WithMany()
            .HasForeignKey(pm => pm.MaterialId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
