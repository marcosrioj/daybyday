using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class MessageEntryConfiguration : IEntityTypeConfiguration<MessageEntry>
{
    public void Configure(EntityTypeBuilder<MessageEntry> builder)
    {
        builder.ToTable("messages", "messages", table =>
        {
            table.HasCheckConstraint("messages_channel", "channel IN ('sms', 'email')");
            table.HasCheckConstraint("messages_direction", "direction IN ('in', 'out')");
            table.HasCheckConstraint("messages_leg", "leg IN ('owner', 'participant')");
            table.HasCheckConstraint(
                "messages_state",
                "state IN ('draft', 'pending', 'accepted', 'sent', 'delivered', 'failed', 'expired', 'suppressed', 'unknown', 'cancelled', 'received')"
            );
            table.HasCheckConstraint(
                "messages_effect",
                "effect IN ('created', 'linked', 'offered', 'suggested', 'applied', 'dismissed')"
            );
            table.HasCheckConstraint("messages_item_kind", "item_kind IN ('task', 'event')");
            table.HasCheckConstraint(
                "messages_item",
                "(item_kind IS NULL) = (item_id IS NULL) AND (CASE WHEN effect IS NULL OR effect = 'offered' THEN item_id IS NULL WHEN effect = 'dismissed' THEN true ELSE item_id IS NOT NULL END)"
            );
        });
        builder.HasKey(row => row.Id).HasName("messages_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Channel).HasColumnName("channel").HasMaxLength(8);
        builder.Property(row => row.ConversationId).HasColumnName("conversation_id");
        builder.Property(row => row.ParticipantId).HasColumnName("participant_id");
        builder.Property(row => row.ReceiptId).HasColumnName("receipt_id");
        builder.Property(row => row.ParentId).HasColumnName("parent_id");
        builder.Property(row => row.Direction).HasColumnName("direction").HasMaxLength(3);
        builder.Property(row => row.Leg).HasColumnName("leg").HasMaxLength(16);
        builder.Property(row => row.Kind).HasColumnName("kind").HasMaxLength(16);
        builder.Property(row => row.Body).HasColumnName("body").HasColumnType("text");
        builder.Property(row => row.IncludeTitle).HasColumnName("include_title");
        builder.Property(row => row.State).HasColumnName("state").HasMaxLength(16);
        builder.Property(row => row.Reason).HasColumnName("reason").HasMaxLength(32);
        builder.Property(row => row.Segments).HasColumnName("segments");
        builder.Property(row => row.Currency).HasColumnName("currency").HasMaxLength(3);
        builder.Property(row => row.EstimateMicros).HasColumnName("estimate_micros");
        builder.Property(row => row.PriceMicros).HasColumnName("price_micros");
        builder.Property(row => row.Source).HasColumnName("source").HasMaxLength(8);
        builder.Property(row => row.Agent).HasColumnName("agent").HasMaxLength(80);
        builder.Property(row => row.NeedsReview).HasColumnName("needs_review");
        builder.Property(row => row.Effect).HasColumnName("effect").HasMaxLength(16);
        builder.Property(row => row.ItemKind).HasColumnName("item_kind").HasMaxLength(8);
        builder.Property(row => row.ItemId).HasColumnName("item_id").HasMaxLength(64);
        builder.Property(row => row.Proposal).HasColumnName("proposal").HasColumnType("text");
        builder.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder.Property(row => row.ReprocessedSortUtc).HasColumnName("reprocessed_sort_utc");
        builder.Property(row => row.AcceptedUtc).HasColumnName("accepted_utc");
        builder.Property(row => row.DeliveredUtc).HasColumnName("delivered_utc");
        builder
            .HasOne<ConversationEntry>()
            .WithMany()
            .HasForeignKey(row => row.ConversationId)
            .HasConstraintName("messages_conversation_fkey")
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasIndex(row => row.ReceiptId)
            .IsUnique()
            .HasFilter("receipt_id IS NOT NULL")
            .HasDatabaseName("messages_receipt");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.ConversationId,
                row.CreatedUtc,
            })
            .HasDatabaseName("messages_conversation");
        builder
            .HasIndex(row => new { row.UserId, row.CreatedUtc })
            .HasFilter("needs_review")
            .HasDatabaseName("messages_review");
    }
}
