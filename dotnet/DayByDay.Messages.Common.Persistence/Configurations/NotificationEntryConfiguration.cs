using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class NotificationEntryConfiguration : IEntityTypeConfiguration<NotificationEntry>
{
    public void Configure(EntityTypeBuilder<NotificationEntry> builder)
    {
        builder.ToTable("notifications", "messages", table =>
        {
            table.HasCheckConstraint("notifications_kind", "kind IN ('record', 'decision')");
            table.HasCheckConstraint("notifications_item_kind", "item_kind IN ('task', 'event')");
            table.HasCheckConstraint("notifications_item", "(item_kind IS NULL) = (item_id IS NULL)");
        });
        builder.HasKey(row => row.Id).HasName("notifications_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Kind).HasColumnName("kind").HasMaxLength(16);
        builder.Property(row => row.ItemKind).HasColumnName("item_kind").HasMaxLength(8);
        builder.Property(row => row.ItemId).HasColumnName("item_id").HasMaxLength(512);
        builder.Property(row => row.ListId).HasColumnName("list_id").HasMaxLength(512);
        builder.Property(row => row.MessageId).HasColumnName("message_id");
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.ReadUtc).HasColumnName("read_utc");
        // A message whose time to be kept is over leaves the record it made in the bell.
        builder
            .HasOne<MessageEntry>()
            .WithMany()
            .HasForeignKey(row => row.MessageId)
            .HasConstraintName("notifications_message_fkey")
            .OnDelete(DeleteBehavior.SetNull);
        // One line for one message, so that work that is done again adds none.
        builder
            .HasIndex(row => new { row.MessageId, row.Kind })
            .IsUnique()
            .HasFilter("message_id IS NOT NULL")
            .HasDatabaseName("notifications_message");
        builder.HasIndex(row => new { row.UserId, row.CreatedUtc }).HasDatabaseName("notifications_time");
    }
}
