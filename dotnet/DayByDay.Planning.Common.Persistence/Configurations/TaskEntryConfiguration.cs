using DayByDay.Common.EntityFramework.Core.Text;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Planning.Common.Persistence.Configurations;

internal sealed class TaskEntryConfiguration : IEntityTypeConfiguration<TaskEntry>
{
    // The documented limit for a task description. A provider may keep fewer characters.
    public const int MaxDescription = 200_000;

    public void Configure(EntityTypeBuilder<TaskEntry> builder)
    {
        builder.ToTable("tasks", "planning", table =>
        {
            table.HasCheckConstraint(
                "tasks_sync_state",
                "sync_state IN ('synced', 'pending_push', 'pending_pull', 'conflict', 'local_only')"
            );
            table.HasCheckConstraint("tasks_priority", "priority BETWEEN 0 AND 3");
        });
        builder.HasKey(row => row.Id).HasName("tasks_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.ListId).HasColumnName("list_id");
        builder.Property(row => row.ParentId).HasColumnName("parent_id");
        builder.Property(row => row.Title).HasColumnName("title").HasMaxLength(1024);
        builder.Property(row => row.Description).HasColumnName("description").HasMaxLength(MaxDescription);
        // Stored copies without accents, kept current by the database. A search that ignores accents reads them.
        builder
            .Property<string>(TaskSearch.Title)
            .HasColumnName("title_folded")
            .HasComputedColumnSql(AccentFold.ColumnSql("title"), stored: true);
        builder
            .Property<string>(TaskSearch.Description)
            .HasColumnName("description_folded")
            .HasComputedColumnSql(AccentFold.ColumnSql("description"), stored: true);
        builder.Property(row => row.DueDate).HasColumnName("due_date");
        builder.Property(row => row.Deadline).HasColumnName("deadline");
        builder.Property(row => row.Completed).HasColumnName("completed");
        builder.Property(row => row.CompletedUtc).HasColumnName("completed_utc");
        builder.Property(row => row.Position).HasColumnName("position");
        builder.Property(row => row.Priority).HasColumnName("priority");
        builder.Property(row => row.EstimateMinutes).HasColumnName("estimate_minutes");
        builder.Property(row => row.RemindersJson).HasColumnName("reminders_json").HasColumnType("jsonb");
        builder.Property(row => row.RecurrenceRule).HasColumnName("recurrence_rule").HasMaxLength(512);
        builder.Property(row => row.ReadOnly).HasColumnName("read_only");
        builder.Property(row => row.LinksJson).HasColumnName("links_json").HasColumnType("jsonb");
        builder.Property(row => row.WebLink).HasColumnName("web_link").HasMaxLength(2048);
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
            .HasOne<TaskListEntry>()
            .WithMany()
            .HasForeignKey(row => row.ListId)
            .HasConstraintName("tasks_list_fkey")
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<TaskEntry>()
            .WithMany()
            .HasForeignKey(row => row.ParentId)
            .HasConstraintName("tasks_parent_fkey")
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
            .HasDatabaseName("tasks_external");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.ListId,
                row.Position,
            })
            .HasDatabaseName("tasks_order");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.UpdatedUtc,
                row.Id,
            })
            .HasDatabaseName("tasks_updated");
        builder.HasIndex(row => new { row.UserId, row.DueDate }).HasDatabaseName("tasks_due");
        builder.HasIndex(row => row.ParentId).HasDatabaseName("tasks_parent");
    }
}
