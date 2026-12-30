using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class AttemptEntryConfiguration : IEntityTypeConfiguration<AttemptEntry>
{
    public void Configure(EntityTypeBuilder<AttemptEntry> builder)
    {
        builder.ToTable("attempts", "messages");
        builder.HasKey(row => row.Id).HasName("attempts_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.DispatchId).HasColumnName("dispatch_id");
        builder.Property(row => row.Reference).HasColumnName("reference").HasMaxLength(32);
        builder.Property(row => row.Provider).HasColumnName("provider").HasMaxLength(16);
        builder.Property(row => row.Account).HasColumnName("account").HasMaxLength(64);
        builder.Property(row => row.ExternalId).HasColumnName("external_id").HasMaxLength(200);
        builder.Property(row => row.Status).HasColumnName("status").HasMaxLength(16);
        builder.Property(row => row.ErrorCode).HasColumnName("error_code");
        builder.Property(row => row.Conflicted).HasColumnName("conflicted");
        builder.Property(row => row.OutboundMicros).HasColumnName("outbound_micros");
        builder.Property(row => row.CarrierMicros).HasColumnName("carrier_micros");
        builder.Property(row => row.Settled).HasColumnName("settled");
        builder.Property(row => row.Checks).HasColumnName("checks");
        builder.Property(row => row.NextCheckUtc).HasColumnName("next_check_utc");
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder
            .HasOne<DispatchEntry>()
            .WithMany()
            .HasForeignKey(row => row.DispatchId)
            .HasConstraintName("attempts_dispatch_fkey")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(row => row.Reference).IsUnique().HasDatabaseName("attempts_reference");
        builder
            .HasIndex(row => new
            {
                row.Provider,
                row.Account,
                row.ExternalId,
            })
            .IsUnique()
            .HasFilter("external_id IS NOT NULL")
            .HasDatabaseName("attempts_message");
        builder.HasIndex(row => row.DispatchId).HasDatabaseName("attempts_dispatch");
        builder
            .HasIndex(row => row.NextCheckUtc)
            .HasFilter("next_check_utc IS NOT NULL")
            .HasDatabaseName("attempts_check");
    }
}
