using MakerLedger.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MakerLedger.Infrastructure.Persistence.Configurations;

internal sealed class FeeScheduleConfiguration : IEntityTypeConfiguration<FeeSchedule>
{
    public void Configure(EntityTypeBuilder<FeeSchedule> builder)
    {
        // Rates like 0.065 need more decimal places than money does.
        foreach (var rate in new[]
                 {
                     nameof(FeeSchedule.TransactionFeeRate), nameof(FeeSchedule.ProcessingFeeRate),
                     nameof(FeeSchedule.RegulatoryFeeRate), nameof(FeeSchedule.OffsiteAdsFeeRate),
                     nameof(FeeSchedule.CurrencyConversionFeeRate), nameof(FeeSchedule.TaxOnFeesRate),
                 })
        {
            builder.Property(rate).HasPrecision(9, 6);
        }

        builder.Property(f => f.ListingFeeUsd).HasPrecision(18, 4);
        builder.Property(f => f.ProcessingFeeFixedCad).HasPrecision(18, 4);
        builder.Property(f => f.Note).HasMaxLength(500);

        builder.HasOne(f => f.Shop)
            .WithMany(s => s.FeeSchedules)
            .HasForeignKey(f => f.ShopId)
            .OnDelete(DeleteBehavior.Cascade);

        // One schedule per start date per shop, so "which rates applied on day X?" always has one answer.
        builder.HasIndex(f => new { f.ShopId, f.EffectiveFrom }).IsUnique();

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_FeeSchedules_RatesAreFractions",
                "[TransactionFeeRate] BETWEEN 0 AND 1 AND [ProcessingFeeRate] BETWEEN 0 AND 1 AND [RegulatoryFeeRate] BETWEEN 0 AND 1 " +
                "AND [OffsiteAdsFeeRate] BETWEEN 0 AND 1 AND [CurrencyConversionFeeRate] BETWEEN 0 AND 1 AND [TaxOnFeesRate] BETWEEN 0 AND 1");
        });
    }
}
