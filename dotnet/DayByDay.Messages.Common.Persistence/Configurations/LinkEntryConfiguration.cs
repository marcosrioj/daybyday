using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class LinkEntryConfiguration : IEntityTypeConfiguration<LinkEntry>
{
    public void Configure(EntityTypeBuilder<LinkEntry> builder)
    {
        builder.ToTable("links", "messages", table =>
        {
            table.HasCheckConstraint("links_item_kind", "item_kind IN ('task', 'event')");
        });
        builder
            .HasKey(row => new
            {
                row.ConversationId,
                row.ItemKind,
                row.ItemId,
            })
            .HasName("links_pkey");
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.ConversationId).HasColumnName("conversation_id");
        builder.Property(row => row.ItemKind).HasColumnName("item_kind").HasMaxLength(8);
        builder.Property(row => row.ItemId).HasColumnName("item_id").HasMaxLength(64);
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        // A conversation whose time to be kept is over takes its links along.
        builder
            .HasOne<ConversationEntry>()
            .WithMany()
            .HasForeignKey(row => row.ConversationId)
            .HasConstraintName("links_conversation_fkey")
            .OnDelete(DeleteBehavior.Cascade);
        // The conversations of one task or event.
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.ItemKind,
                row.ItemId,
            })
            .HasDatabaseName("links_item");
    }
}
