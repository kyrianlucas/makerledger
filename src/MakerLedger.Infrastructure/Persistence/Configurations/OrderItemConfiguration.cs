using MakerLedger.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MakerLedger.Infrastructure.Persistence.Configurations;

internal sealed class OrderItemConfiguration : IEntityTypeConfiguration<OrderItem>
{
    public void Configure(EntityTypeBuilder<OrderItem> builder)
    {
        builder.Property(i => i.EtsyTransactionId).HasMaxLength(32);
        builder.Property(i => i.ItemName).HasMaxLength(300);
        builder.Property(i => i.Sku).HasMaxLength(64);

        builder.HasOne(i => i.Order)
            .WithMany(o => o.Items)
            .HasForeignKey(i => i.OrderId)
            .OnDelete(DeleteBehavior.Cascade);

        // Restrict: a product that has sales can't be deleted (archive it with IsActive = false instead),
        // so old profit reports never lose their history.
        builder.HasOne(i => i.Product)
            .WithMany()
            .HasForeignKey(i => i.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(i => new { i.OrderId, i.EtsyTransactionId }).IsUnique();

        builder.ToTable(t => t.HasCheckConstraint("CK_OrderItems_QuantityPositive", "[Quantity] > 0"));

        builder.Ignore(i => i.LineTotal);
    }
}
