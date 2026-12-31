using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class PreferenceEntryConfiguration : IEntityTypeConfiguration<PreferenceEntry>
{
    public void Configure(EntityTypeBuilder<PreferenceEntry> builder)
    {
        builder.ToTable("preferences", "messages", table =>
        {
            table.HasCheckConstraint(
                "preferences_scope",
                "channel IN ('', 'sms', 'email') AND (channel <> '' OR account_id IS NULL)"
            );
            table.HasCheckConstraint("preferences_creation", "creation IN ('off', 'review', 'automatic')");
            table.HasCheckConstraint("preferences_allowed", "allowed_utc IS NULL OR account_id IS NOT NULL");
            table.HasCheckConstraint(
                "preferences_unlinked_keep_days",
                "unlinked_keep_days IS NULL OR (channel = '' AND unlinked_keep_days BETWEEN 1 AND 1095)"
            );
        });
        builder.HasKey(row => row.Id).HasName("preferences_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Channel).HasColumnName("channel").HasMaxLength(8);
        builder.Property(row => row.AccountId).HasColumnName("account_id");
        builder.Property(row => row.Replies).HasColumnName("replies");
        builder.Property(row => row.Matching).HasColumnName("matching");
        builder.Property(row => row.Confirmations).HasColumnName("confirmations");
        builder.Property(row => row.Actions).HasColumnName("actions");
        builder.Property(row => row.Relay).HasColumnName("relay");
        builder.Property(row => row.Sorting).HasColumnName("sorting");
        builder.Property(row => row.Creation).HasColumnName("creation").HasMaxLength(16);
        builder.Property(row => row.Linking).HasColumnName("linking");
        builder.Property(row => row.Suggestions).HasColumnName("suggestions");
        builder.Property(row => row.Notices).HasColumnName("notices");
        builder.Property(row => row.UnlinkedKeepDays).HasColumnName("unlinked_keep_days");
        builder.Property(row => row.TaskListId).HasColumnName("task_list_id").HasMaxLength(512);
        builder.Property(row => row.Zone).HasColumnName("zone").HasMaxLength(100);
        builder.Property(row => row.PausedUtc).HasColumnName("paused_utc");
        builder.Property(row => row.AllowedUtc).HasColumnName("allowed_utc");
        builder.Property(row => row.AllowedNotice).HasColumnName("allowed_notice").HasMaxLength(16);
        builder.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.Channel,
                row.AccountId,
            })
            .IsUnique()
            .AreNullsDistinct(false)
            .HasDatabaseName("preferences_scope");
    }
}
