using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Sms.Common.Persistence.Configurations;

internal sealed class ConversationEntryConfiguration : IEntityTypeConfiguration<ConversationEntry>
{
    public void Configure(EntityTypeBuilder<ConversationEntry> builder)
    {
        builder.ToTable("conversations", "sms", table =>
        {
            table.HasCheckConstraint(
                "conversations_kind",
                "(kind = 'personal' AND participant_id IS NULL) OR (kind = 'guest' AND participant_id IS NOT NULL)"
            );
            table.HasCheckConstraint("conversations_item_kind", "item_kind IN ('task', 'event')");
            table.HasCheckConstraint("conversations_item", "(item_kind IS NULL) = (item_id IS NULL)");
            table.HasCheckConstraint("conversations_state", "state IN ('open', 'closed')");
        });
        builder.HasKey(row => row.Id).HasName("conversations_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Kind).HasColumnName("kind").HasMaxLength(16);
        builder.Property(row => row.ParticipantId).HasColumnName("participant_id");
        builder.Property(row => row.AssignmentId).HasColumnName("assignment_id");
        builder.Property(row => row.ItemKind).HasColumnName("item_kind").HasMaxLength(8);
        builder.Property(row => row.ItemId).HasColumnName("item_id").HasMaxLength(64);
        builder.Property(row => row.Title).HasColumnName("title").HasColumnType("text");
        builder.Property(row => row.StartUtc).HasColumnName("start_utc");
        builder.Property(row => row.ItemDate).HasColumnName("item_date");
        builder.Property(row => row.Facts).HasColumnName("facts").HasMaxLength(64);
        builder.Property(row => row.State).HasColumnName("state").HasMaxLength(16);
        builder.Property(row => row.ConfirmedUtc).HasColumnName("confirmed_utc");
        builder.Property(row => row.IntroducedUtc).HasColumnName("introduced_utc");
        builder.Property(row => row.NeedsReview).HasColumnName("needs_review");
        builder.Property(row => row.Unread).HasColumnName("unread");
        builder.Property(row => row.ExpiresUtc).HasColumnName("expires_utc");
        builder.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder
            .HasOne<ParticipantEntry>()
            .WithMany()
            .HasForeignKey(row => row.ParticipantId)
            .HasConstraintName("conversations_participant_fkey")
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<AssignmentEntry>()
            .WithMany()
            .HasForeignKey(row => row.AssignmentId)
            .HasConstraintName("conversations_assignment_fkey")
            .OnDelete(DeleteBehavior.Restrict);
        // One open conversation for a person and an item, and one free one. The user's own ones have no participant.
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.ItemKind,
                row.ItemId,
                row.ParticipantId,
            })
            .IsUnique()
            .AreNullsDistinct(false)
            .HasFilter("state = 'open'")
            .HasDatabaseName("conversations_open");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.UpdatedUtc,
                row.Id,
            })
            .HasDatabaseName("conversations_time");
    }
}
