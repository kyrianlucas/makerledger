using MakerLedger.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MakerLedger.Infrastructure.Persistence.Configurations;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.Property(p => p.Name).HasMaxLength(200);
        builder.Property(p => p.Sku).HasMaxLength(64);
        builder.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20); // stored as "Physical"/"Digital", readable in SQL

        builder.HasOne(p => p.Shop)
            .WithMany(s => s.Products)
            .HasForeignKey(p => p.ShopId)
            .OnDelete(DeleteBehavior.Cascade);

        // A SKU must be unique inside one shop (but two shops may reuse the same SKU).
        // The filter lets many products have no SKU at all.
        builder.HasIndex(p => new { p.ShopId, p.Sku })
            .IsUnique()
            .HasFilter("[Sku] IS NOT NULL");

        // Database-level safety net for the rule "digital products have no stock".
        builder.ToTable(t => t.HasCheckConstraint(
            "CK_Products_DigitalHasNoStock",
            "[Kind] <> 'Digital' OR ([StockQuantity] IS NULL AND [LowStockThreshold] IS NULL)"));

        builder.Property(p => p.RowVersion).IsRowVersion();

        builder.Ignore(p => p.TracksStock);
        builder.Ignore(p => p.IsMadeAhead);
        builder.Ignore(p => p.IsMadeToOrder);
        builder.Ignore(p => p.IsLowStock);
    }
}
