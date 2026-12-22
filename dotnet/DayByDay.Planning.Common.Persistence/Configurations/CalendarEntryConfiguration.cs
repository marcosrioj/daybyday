using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Planning.Common.Persistence.Configurations;

internal sealed class CalendarEntryConfiguration : IEntityTypeConfiguration<CalendarEntry>
{
    public void Configure(EntityTypeBuilder<CalendarEntry> builder)
    {
        builder.ToTable("calendars", "planning", table =>
            table.HasCheckConstraint(
                "calendars_sync_state",
                "sync_state IN ('synced', 'pending_push', 'pending_pull', 'conflict', 'local_only')"
            )
        );
        builder.HasKey(row => row.Id).HasName("calendars_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Title).HasColumnName("title").HasMaxLength(1024);
        builder.Property(row => row.Zone).HasColumnName("zone").HasMaxLength(64);
        builder.Property(row => row.Primary).HasColumnName("is_primary");
        builder.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder.Property(row => row.DeletedUtc).HasColumnName("deleted_utc");
        builder.Property(row => row.Provider).HasColumnName("provider").HasMaxLength(16);
        builder.Property(row => row.ExternalId).HasColumnName("external_id").HasMaxLength(256);
        builder.Property(row => row.ExternalEtag).HasColumnName("external_etag").HasMaxLength(256);
        builder.Property(row => row.SyncState).HasColumnName("sync_state").HasMaxLength(16);
        builder.Property(row => row.LastSyncedUtc).HasColumnName("last_synced_utc");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.Provider,
                row.ExternalId,
            })
            .IsUnique()
            .HasFilter("external_id IS NOT NULL")
            .HasDatabaseName("calendars_external");
        builder
            .HasIndex(row => row.UserId)
            .IsUnique()
            .HasFilter("is_primary AND deleted_utc IS NULL")
            .HasDatabaseName("calendars_primary");
    }
}
