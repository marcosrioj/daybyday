using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class UsageEntryConfiguration : IEntityTypeConfiguration<UsageEntry>
{
    public void Configure(EntityTypeBuilder<UsageEntry> builder)
    {
        builder.ToTable("usage", "messages", table =>
        {
            table.HasCheckConstraint(
                "usage_category",
                "category IN ('outbound', 'carrier', 'inbound', 'number', 'verification', 'registration')"
            );
        });
        builder
            .HasKey(row => new
            {
                row.Day,
                row.Provider,
                row.Category,
                row.Currency,
            })
            .HasName("usage_pkey");
        builder.Property(row => row.Day).HasColumnName("day");
        builder.Property(row => row.Provider).HasColumnName("provider").HasMaxLength(16);
        builder.Property(row => row.Category).HasColumnName("category").HasMaxLength(16);
        builder.Property(row => row.Currency).HasColumnName("currency").HasMaxLength(3);
        builder.Property(row => row.Units).HasColumnName("units");
        builder.Property(row => row.EstimatedMicros).HasColumnName("estimated_micros");
        builder.Property(row => row.SettledMicros).HasColumnName("settled_micros");
        builder.Property(row => row.ActualMicros).HasColumnName("actual_micros");
    }
}
