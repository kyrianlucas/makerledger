using MakerLedger.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MakerLedger.Infrastructure.Persistence.Configurations;

internal sealed class ImportBatchConfiguration : IEntityTypeConfiguration<ImportBatch>
{
    public void Configure(EntityTypeBuilder<ImportBatch> builder)
    {
        builder.Property(b => b.Source).HasMaxLength(30);
        builder.Property(b => b.FileName).HasMaxLength(260);
        builder.Property(b => b.FileSha256).HasMaxLength(64).IsFixedLength();

        builder.HasOne(b => b.Shop)
            .WithMany(s => s.ImportBatches)
            .HasForeignKey(b => b.ShopId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(b => new { b.ShopId, b.FileSha256 });
    }
}
