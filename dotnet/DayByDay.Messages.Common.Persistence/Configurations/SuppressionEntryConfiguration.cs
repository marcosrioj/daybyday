using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class SuppressionEntryConfiguration : IEntityTypeConfiguration<SuppressionEntry>
{
    public void Configure(EntityTypeBuilder<SuppressionEntry> builder)
    {
        builder.ToTable("suppressions", "messages", table =>
        {
            table.HasCheckConstraint("suppressions_reason", "reason IN ('stop', 'withdrawal', 'provider')");
        });
        builder.HasKey(row => row.Id).HasName("suppressions_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.Provider).HasColumnName("provider").HasMaxLength(16);
        builder.Property(row => row.ServiceSid).HasColumnName("service_sid").HasMaxLength(34);
        builder.Property(row => row.Recipient).HasColumnName("recipient").HasMaxLength(64);
        builder.Property(row => row.Reason).HasColumnName("reason").HasMaxLength(16);
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.LiftedUtc).HasColumnName("lifted_utc");
        builder
            .HasIndex(row => new
            {
                row.Provider,
                row.ServiceSid,
                row.Recipient,
            })
            .IsUnique()
            .HasFilter("lifted_utc IS NULL")
            .HasDatabaseName("suppressions_active");
        builder
            .HasIndex(row => new { row.Recipient, row.CreatedUtc })
            .HasDatabaseName("suppressions_recipient");
    }
}
