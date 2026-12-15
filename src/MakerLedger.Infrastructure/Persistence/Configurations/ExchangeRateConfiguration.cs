using MakerLedger.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MakerLedger.Infrastructure.Persistence.Configurations;

internal sealed class ExchangeRateConfiguration : IEntityTypeConfiguration<ExchangeRate>
{
    public void Configure(EntityTypeBuilder<ExchangeRate> builder)
    {
        builder.Property(r => r.CurrencyCode).HasMaxLength(3).IsFixedLength();
        builder.Property(r => r.RateToCad).HasPrecision(18, 6);
        builder.Property(r => r.Source).HasMaxLength(30);

        builder.HasIndex(r => new { r.CurrencyCode, r.Date }).IsUnique();

        builder.ToTable(t => t.HasCheckConstraint("CK_ExchangeRates_Positive", "[RateToCad] > 0"));
    }
}
