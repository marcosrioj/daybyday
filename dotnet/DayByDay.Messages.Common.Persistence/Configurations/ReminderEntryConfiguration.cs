using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class ReminderEntryConfiguration : IEntityTypeConfiguration<ReminderEntry>
{
    public void Configure(EntityTypeBuilder<ReminderEntry> builder)
    {
        builder.ToTable("reminders", "messages", table =>
        {
            table.HasCheckConstraint(
                "reminders_channel",
                "(channel = 'sms' AND mailbox_id IS NULL) OR (channel = 'email' AND mailbox_id IS NOT NULL)"
            );
            table.HasCheckConstraint("reminders_state", "state IN ('active', 'ended')");
            table.HasCheckConstraint("reminders_item_kind", "item_kind IN ('task', 'event')");
            table.HasCheckConstraint("reminders_lead", "lead_minutes BETWEEN 0 AND 20160");
        });
        builder.HasKey(row => row.Id).HasName("reminders_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Channel).HasColumnName("channel").HasMaxLength(8);
        builder.Property(row => row.MailboxId).HasColumnName("mailbox_id");
        builder.Property(row => row.ItemKind).HasColumnName("item_kind").HasMaxLength(8);
        builder.Property(row => row.ItemId).HasColumnName("item_id").HasMaxLength(64);
        builder.Property(row => row.LeadMinutes).HasColumnName("lead_minutes");
        builder.Property(row => row.State).HasColumnName("state").HasMaxLength(16);
        builder.Property(row => row.Reason).HasColumnName("reason").HasMaxLength(32);
        builder.Property(row => row.Round).HasColumnName("round");
        builder.Property(row => row.DueUtc).HasColumnName("due_utc");
        builder.Property(row => row.AnnouncedUtc).HasColumnName("announced_utc");
        builder.Property(row => row.SnoozedUtc).HasColumnName("snoozed_utc");
        builder.Property(row => row.MessageId).HasColumnName("message_id");
        builder.Property(row => row.CheckUtc).HasColumnName("check_utc");
        builder.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.ItemKind,
                row.ItemId,
                row.Channel,
            })
            .IsUnique()
            .HasDatabaseName("reminders_item");
        builder
            .HasOne<MailboxEntry>()
            .WithMany()
            .HasForeignKey(row => row.MailboxId)
            .HasConstraintName("reminders_mailbox_fkey")
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasIndex(row => row.CheckUtc)
            .HasFilter("state = 'active'")
            .HasDatabaseName("reminders_check");
    }
}
