using MakerLedger.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MakerLedger.Infrastructure.Persistence.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.Property(o => o.EtsyOrderId).HasMaxLength(32);
        builder.Property(o => o.CurrencyCode).HasMaxLength(3).IsFixedLength();
        builder.Property(o => o.ImportedAt).HasDefaultValueSql("SYSDATETIMEOFFSET()");

        builder.HasOne(o => o.Shop)
            .WithMany(s => s.Orders)
            .HasForeignKey(o => o.ShopId)
            .OnDelete(DeleteBehavior.Cascade);

        // NoAction: deleting the shop already removes both the batches and the orders (two paths would clash in SQL Server).
        builder.HasOne(o => o.ImportBatch)
            .WithMany()
            .HasForeignKey(o => o.ImportBatchId)
            .OnDelete(DeleteBehavior.NoAction);

        // THE duplicate guard: the database itself refuses a second copy of the same Etsy order in a shop,
        // even if the importer code had a bug.
        builder.HasIndex(o => new { o.ShopId, o.EtsyOrderId }).IsUnique();

        // Reports filter by shop and date range constantly.
        builder.HasIndex(o => new { o.ShopId, o.OrderDate });
    }
}
