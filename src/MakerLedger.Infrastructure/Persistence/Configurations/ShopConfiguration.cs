using MakerLedger.Core.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MakerLedger.Infrastructure.Persistence.Configurations;

internal sealed class ShopConfiguration : IEntityTypeConfiguration<Shop>
{
    public void Configure(EntityTypeBuilder<Shop> builder)
    {
        builder.Property(s => s.Name).HasMaxLength(100);
        builder.Property(s => s.CurrencyCode).HasMaxLength(3).IsFixedLength();
        builder.Property(s => s.CreatedAt).HasDefaultValueSql("SYSDATETIMEOFFSET()");

        // Each shop belongs to one Identity user. Core doesn't know about Identity,
        // so the relationship is described here, without a navigation property.
        // Deleting a user account deletes their shops (and, through them, all their data).
        builder.HasOne<IdentityUser>()
            .WithMany()
            .HasForeignKey(s => s.OwnerId)
            .OnDelete(DeleteBehavior.Cascade);

        // A user can't have two shops with the same name (it would be confusing in the shop switcher).
        builder.HasIndex(s => new { s.OwnerId, s.Name }).IsUnique();

        // Deleting a shop deletes its products, materials and orders (configured on the child side).
    }
}
