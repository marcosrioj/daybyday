using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class AttachmentEntryConfiguration : IEntityTypeConfiguration<AttachmentEntry>
{
    public void Configure(EntityTypeBuilder<AttachmentEntry> builder)
    {
        builder.ToTable("attachments", "messages");
        builder.HasKey(row => row.Id).HasName("attachments_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.MessageId).HasColumnName("message_id");
        builder.Property(row => row.Position).HasColumnName("position");
        builder.Property(row => row.Name).HasColumnName("name").HasColumnType("text");
        builder.Property(row => row.ContentType).HasColumnName("content_type").HasMaxLength(255);
        builder.Property(row => row.SizeBytes).HasColumnName("size_bytes");
        builder.Property(row => row.PartId).HasColumnName("part_id").HasMaxLength(64);
        builder
            .HasOne<MessageEntry>()
            .WithMany()
            .HasForeignKey(row => row.MessageId)
            .HasConstraintName("attachments_message_fkey")
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasIndex(row => new { row.MessageId, row.Position })
            .IsUnique()
            .HasDatabaseName("attachments_position");
    }
}
