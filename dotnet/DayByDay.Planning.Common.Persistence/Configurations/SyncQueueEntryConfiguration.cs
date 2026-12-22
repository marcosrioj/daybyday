using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Planning.Common.Persistence.Configurations;

internal sealed class SyncQueueEntryConfiguration : IEntityTypeConfiguration<SyncQueueEntry>
{
    public void Configure(EntityTypeBuilder<SyncQueueEntry> builder)
    {
        builder.ToTable("sync_queue", "planning", table =>
        {
            table.HasCheckConstraint("sync_queue_kind", "kind IN ('task', 'event', 'task_list')");
            table.HasCheckConstraint("sync_queue_state", "state IN ('queued', 'conflict')");
        });
        builder.HasKey(row => row.Id).HasName("sync_queue_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Provider).HasColumnName("provider").HasMaxLength(16);
        builder.Property(row => row.Kind).HasColumnName("kind").HasMaxLength(16);
        builder.Property(row => row.RecordId).HasColumnName("record_id");
        builder.Property(row => row.State).HasColumnName("state").HasMaxLength(16);
        builder.Property(row => row.Attempts).HasColumnName("attempts");
        builder.Property(row => row.NextAttemptUtc).HasColumnName("next_attempt_utc");
        builder.Property(row => row.LastError).HasColumnName("last_error").HasMaxLength(64);
        builder.Property(row => row.RemoteJson).HasColumnName("remote_json").HasColumnType("jsonb");
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.Kind,
                row.RecordId,
            })
            .IsUnique()
            .HasDatabaseName("sync_queue_record");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.State,
                row.NextAttemptUtc,
            })
            .HasDatabaseName("sync_queue_due");
    }
}
