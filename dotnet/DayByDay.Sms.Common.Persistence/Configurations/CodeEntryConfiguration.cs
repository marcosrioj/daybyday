using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Sms.Common.Persistence.Configurations;

internal sealed class CodeEntryConfiguration : IEntityTypeConfiguration<CodeEntry>
{
    public void Configure(EntityTypeBuilder<CodeEntry> builder)
    {
        builder.ToTable("codes", "sms", table =>
        {
            table.HasCheckConstraint("codes_role", "role IN ('owner', 'participant')");
            table.HasCheckConstraint("codes_action", "action IN ('item', 'invite', 'answer')");
        });
        builder.HasKey(row => row.Id).HasName("codes_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.AssignmentId).HasColumnName("assignment_id");
        builder.Property(row => row.Digest).HasColumnName("digest").HasMaxLength(64);
        builder.Property(row => row.Sender).HasColumnName("sender").HasMaxLength(64);
        builder.Property(row => row.Role).HasColumnName("role").HasMaxLength(16);
        builder.Property(row => row.Action).HasColumnName("action").HasMaxLength(16);
        builder.Property(row => row.ConversationId).HasColumnName("conversation_id");
        builder.Property(row => row.MessageId).HasColumnName("message_id");
        builder.Property(row => row.ItemVersion).HasColumnName("item_version").HasMaxLength(32);
        builder.Property(row => row.Facts).HasColumnName("facts").HasMaxLength(64);
        builder.Property(row => row.ExpiresUtc).HasColumnName("expires_utc");
        builder.Property(row => row.UsedUtc).HasColumnName("used_utc");
        builder.Property(row => row.UsedBy).HasColumnName("used_by");
        builder.Property(row => row.RevokedUtc).HasColumnName("revoked_utc");
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder
            .HasOne<ConversationEntry>()
            .WithMany()
            .HasForeignKey(row => row.ConversationId)
            .HasConstraintName("codes_conversation_fkey")
            .OnDelete(DeleteBehavior.Restrict);
        // A code is never given out twice by one number for one user, not even after it was used.
        builder
            .HasIndex(row => new { row.AssignmentId, row.Digest })
            .IsUnique()
            .HasDatabaseName("codes_digest");
        builder.HasIndex(row => row.ConversationId).HasDatabaseName("codes_conversation");
    }
}
