using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class CounterEntryConfiguration : IEntityTypeConfiguration<CounterEntry>
{
    public void Configure(EntityTypeBuilder<CounterEntry> builder)
    {
        builder.ToTable("counters", "messages");
        builder
            .HasKey(row => new
            {
                row.Kind,
                row.Subject,
                row.WindowUtc,
            })
            .HasName("counters_pkey");
        builder.Property(row => row.Kind).HasColumnName("kind").HasMaxLength(32);
        builder.Property(row => row.Subject).HasColumnName("subject").HasMaxLength(64);
        builder.Property(row => row.WindowUtc).HasColumnName("window_utc");
        builder.Property(row => row.Count).HasColumnName("count");
        builder.Property(row => row.ExpiresUtc).HasColumnName("expires_utc");
        builder.HasIndex(row => row.ExpiresUtc).HasDatabaseName("counters_expiry");
    }
}
