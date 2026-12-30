using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class DispatchEntryConfiguration : IEntityTypeConfiguration<DispatchEntry>
{
    public void Configure(EntityTypeBuilder<DispatchEntry> builder)
    {
        builder.ToTable("dispatches", "messages", table =>
        {
            table.HasCheckConstraint("dispatches_account", "(assignment_id IS NULL) <> (mailbox_id IS NULL)");
            table.HasCheckConstraint("dispatches_state", "state IN ('queued', 'claimed', 'sending', 'done')");
            table.HasCheckConstraint(
                "dispatches_use",
                "use IN ('reminders', 'notifications', 'appointments', 'replies', 'control', 'email')"
            );
        });
        builder.HasKey(row => row.Id).HasName("dispatches_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Key).HasColumnName("key").HasMaxLength(80);
        builder.Property(row => row.Purpose).HasColumnName("purpose").HasMaxLength(16);
        builder.Property(row => row.Use).HasColumnName("use").HasMaxLength(16);
        builder.Property(row => row.Provider).HasColumnName("provider").HasMaxLength(16);
        builder.Property(row => row.AssignmentId).HasColumnName("assignment_id");
        builder.Property(row => row.MailboxId).HasColumnName("mailbox_id");
        builder.Property(row => row.Recipient).HasColumnName("recipient").HasColumnType("text");
        builder.Property(row => row.Destination).HasColumnName("destination").HasMaxLength(64);
        builder.Property(row => row.Facts).HasColumnName("facts").HasMaxLength(64);
        builder.Property(row => row.State).HasColumnName("state").HasMaxLength(16);
        builder.Property(row => row.NotBeforeUtc).HasColumnName("not_before_utc");
        builder.Property(row => row.ExpiresUtc).HasColumnName("expires_utc");
        builder.Property(row => row.Attempts).HasColumnName("attempts");
        builder.Property(row => row.ClaimId).HasColumnName("claim_id").IsConcurrencyToken();
        builder.Property(row => row.ClaimedUntilUtc).HasColumnName("claimed_until_utc");
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder
            .HasOne<MessageEntry>()
            .WithOne()
            .HasForeignKey<DispatchEntry>(row => row.Id)
            .HasConstraintName("dispatches_message_fkey")
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<MailboxEntry>()
            .WithMany()
            .HasForeignKey(row => row.MailboxId)
            .HasConstraintName("dispatches_mailbox_fkey")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(row => new { row.UserId, row.Key }).IsUnique().HasDatabaseName("dispatches_key");
        builder
            .HasIndex(row => row.NotBeforeUtc)
            .HasFilter("state IN ('queued', 'claimed')")
            .HasDatabaseName("dispatches_due");
    }
}
