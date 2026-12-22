using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Planning.Common.Persistence.Configurations;

internal sealed class EventEntryConfiguration : IEntityTypeConfiguration<EventEntry>
{
    public const int MaxDescription = 200_000;

    public void Configure(EntityTypeBuilder<EventEntry> builder)
    {
        builder.ToTable("events", "planning", table =>
        {
            table.HasCheckConstraint(
                "events_sync_state",
                "sync_state IN ('synced', 'pending_push', 'pending_pull', 'conflict', 'local_only')"
            );
            table.HasCheckConstraint(
                "events_schedule",
                "(start_utc IS NOT NULL AND end_utc IS NOT NULL AND start_date IS NULL AND end_date IS NULL)"
                    + " OR (start_utc IS NULL AND end_utc IS NULL AND start_date IS NOT NULL AND end_date IS NOT NULL)"
            );
        });
        builder.HasKey(row => row.Id).HasName("events_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.CalendarId).HasColumnName("calendar_id");
        builder.Property(row => row.Title).HasColumnName("title").HasMaxLength(1024);
        builder.Property(row => row.Description).HasColumnName("description").HasMaxLength(MaxDescription);
        builder.Property(row => row.Location).HasColumnName("location").HasMaxLength(1024);
        builder.Property(row => row.StartUtc).HasColumnName("start_utc");
        builder.Property(row => row.EndUtc).HasColumnName("end_utc");
        builder.Property(row => row.StartDate).HasColumnName("start_date");
        builder.Property(row => row.EndDate).HasColumnName("end_date");
        builder.Property(row => row.Zone).HasColumnName("zone").HasMaxLength(64);
        builder.Property(row => row.RecurrenceRule).HasColumnName("recurrence_rule").HasMaxLength(512);
        builder.Property(row => row.SeriesId).HasColumnName("series_id");
        builder.Property(row => row.OriginalStartUtc).HasColumnName("original_start_utc");
        builder.Property(row => row.OriginalStartDate).HasColumnName("original_start_date");
        builder.Property(row => row.Cancelled).HasColumnName("cancelled");
        builder.Property(row => row.Visibility).HasColumnName("visibility").HasMaxLength(16);
        builder.Property(row => row.Transparency).HasColumnName("transparency").HasMaxLength(16);
        builder.Property(row => row.ColorId).HasColumnName("color_id").HasMaxLength(8);
        builder.Property(row => row.ReminderMode).HasColumnName("reminder_mode").HasMaxLength(8);
        builder.Property(row => row.RemindersJson).HasColumnName("reminders_json").HasColumnType("jsonb");
        builder.Property(row => row.AttendeesJson).HasColumnName("attendees_json").HasColumnType("jsonb");
        builder.Property(row => row.MeetingLink).HasColumnName("meeting_link").HasMaxLength(2048);
        builder.Property(row => row.WebLink).HasColumnName("web_link").HasMaxLength(2048);
        builder.Property(row => row.Completed).HasColumnName("completed");
        builder.Property(row => row.ReadOnly).HasColumnName("read_only");
        builder.Property(row => row.Source).HasColumnName("source").HasMaxLength(8);
        builder.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder.Property(row => row.DeletedUtc).HasColumnName("deleted_utc");
        builder.Property(row => row.Provider).HasColumnName("provider").HasMaxLength(16);
        builder.Property(row => row.ExternalId).HasColumnName("external_id").HasMaxLength(256);
        builder.Property(row => row.ExternalEtag).HasColumnName("external_etag").HasMaxLength(256);
        builder.Property(row => row.SyncState).HasColumnName("sync_state").HasMaxLength(16);
        builder.Property(row => row.LastSyncedUtc).HasColumnName("last_synced_utc");
        builder.Property(row => row.PushTruncated).HasColumnName("push_truncated").HasDefaultValue(false);
        builder
            .HasOne<CalendarEntry>()
            .WithMany()
            .HasForeignKey(row => row.CalendarId)
            .HasConstraintName("events_calendar_fkey")
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<EventEntry>()
            .WithMany()
            .HasForeignKey(row => row.SeriesId)
            .HasConstraintName("events_series_fkey")
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.Provider,
                row.ExternalId,
            })
            .IsUnique()
            .HasFilter("external_id IS NOT NULL")
            .HasDatabaseName("events_external");
        builder.HasIndex(row => new { row.UserId, row.StartUtc }).HasDatabaseName("events_start");
        builder.HasIndex(row => new { row.UserId, row.StartDate }).HasDatabaseName("events_start_date");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.UpdatedUtc,
                row.Id,
            })
            .HasDatabaseName("events_updated");
        builder.HasIndex(row => row.SeriesId).HasDatabaseName("events_series");
    }
}
