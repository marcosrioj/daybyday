using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class EmailEntryConfiguration : IEntityTypeConfiguration<EmailEntry>
{
    public void Configure(EntityTypeBuilder<EmailEntry> builder)
    {
        builder.ToTable("emails", "messages", table =>
        {
            table.HasCheckConstraint(
                "emails_nature",
                "nature IN ('person', 'automatic', 'list', 'calendar', 'away', 'bounce')"
            );
        });
        builder.HasKey(row => row.Id).HasName("emails_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.MailboxId).HasColumnName("mailbox_id");
        builder.Property(row => row.ExternalId).HasColumnName("external_id").HasMaxLength(200);
        builder.Property(row => row.ThreadId).HasColumnName("thread_id").HasMaxLength(200);
        builder.Property(row => row.DraftId).HasColumnName("draft_id").HasMaxLength(200);
        builder.Property(row => row.HeaderId).HasColumnName("header_id").HasColumnType("text");
        builder.Property(row => row.HeaderDigest).HasColumnName("header_digest").HasMaxLength(64);
        builder.Property(row => row.References).HasColumnName("reference_ids").HasColumnType("text");
        builder.Property(row => row.Subject).HasColumnName("subject").HasColumnType("text");
        builder.Property(row => row.Sender).HasColumnName("sender").HasColumnType("text");
        builder.Property(row => row.SenderDigest).HasColumnName("sender_digest").HasMaxLength(64);
        builder.Property(row => row.ReplyTo).HasColumnName("reply_to").HasColumnType("text");
        builder.Property(row => row.To).HasColumnName("to_list").HasColumnType("text");
        builder.Property(row => row.Cc).HasColumnName("cc_list").HasColumnType("text");
        builder.Property(row => row.Bcc).HasColumnName("bcc_list").HasColumnType("text");
        builder.Property(row => row.Nature).HasColumnName("nature").HasMaxLength(16);
        builder.Property(row => row.Verified).HasColumnName("verified");
        builder.Property(row => row.Kept).HasColumnName("kept");
        builder.Property(row => row.Shortened).HasColumnName("shortened");
        builder.Property(row => row.Seen).HasColumnName("seen");
        builder.Property(row => row.Starred).HasColumnName("starred");
        builder.Property(row => row.Inbox).HasColumnName("inbox");
        builder.Property(row => row.Spam).HasColumnName("spam");
        builder.Property(row => row.Trashed).HasColumnName("trashed");
        builder.Property(row => row.FlaggedUtc).HasColumnName("flagged_utc");
        builder.Property(row => row.MissingUtc).HasColumnName("missing_utc");
        builder.Property(row => row.ContentKey).HasColumnName("content_key").HasMaxLength(200);
        builder.Property(row => row.ContentDigest).HasColumnName("content_digest").HasMaxLength(64);
        builder.Property(row => row.ContentSecret).HasColumnName("content_secret").HasColumnType("text");
        builder.Property(row => row.SavedUtc).HasColumnName("saved_utc");
        builder
            .HasOne<MessageEntry>()
            .WithOne()
            .HasForeignKey<EmailEntry>(row => row.Id)
            .HasConstraintName("emails_message_fkey")
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasOne<MailboxEntry>()
            .WithMany()
            .HasForeignKey(row => row.MailboxId)
            .HasConstraintName("emails_mailbox_fkey")
            .OnDelete(DeleteBehavior.Restrict);
        // One message of a mailbox is one message here, however it was found.
        builder
            .HasIndex(row => new { row.MailboxId, row.ExternalId })
            .IsUnique()
            .HasFilter("external_id IS NOT NULL")
            .HasDatabaseName("emails_message");
        builder
            .HasIndex(row => new { row.MailboxId, row.DraftId })
            .IsUnique()
            .HasFilter("draft_id IS NOT NULL")
            .HasDatabaseName("emails_draft");
        builder
            .HasIndex(row => new { row.UserId, row.HeaderDigest })
            .HasFilter("header_digest IS NOT NULL")
            .HasDatabaseName("emails_header");
    }
}
