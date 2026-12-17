using MakerLedger.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MakerLedger.Infrastructure.Persistence.Configurations;

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.Property(s => s.Change).HasPrecision(18, 3);
        builder.Property(s => s.QuantityAfter).HasPrecision(18, 3);
        builder.Property(s => s.Reason).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.Note).HasMaxLength(500);

        // Deleting the shop deletes its history. The other links use NoAction because SQL Server
        // allows only one cascade path into a table (Shop -> here already is one).
        builder.HasOne(s => s.Shop).WithMany().HasForeignKey(s => s.ShopId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(s => s.Product).WithMany().HasForeignKey(s => s.ProductId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne(s => s.Material).WithMany().HasForeignKey(s => s.MaterialId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne(s => s.Order).WithMany().HasForeignKey(s => s.OrderId).OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(s => new { s.ShopId, s.CreatedAt });

        builder.ToTable(t => t.HasCheckConstraint(
            "CK_StockMovements_ExactlyOneItem",
            "([ProductId] IS NULL AND [MaterialId] IS NOT NULL) OR ([ProductId] IS NOT NULL AND [MaterialId] IS NULL)"));
    }
}
