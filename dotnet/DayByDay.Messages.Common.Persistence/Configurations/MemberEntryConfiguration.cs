using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class MemberEntryConfiguration : IEntityTypeConfiguration<MemberEntry>
{
    public void Configure(EntityTypeBuilder<MemberEntry> builder)
    {
        builder.ToTable("members", "messages");
        builder.HasKey(row => new { row.ConversationId, row.ParticipantId }).HasName("members_pkey");
        builder.Property(row => row.ConversationId).HasColumnName("conversation_id");
        builder.Property(row => row.ParticipantId).HasColumnName("participant_id");
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.ToldUtc).HasColumnName("told_utc");
        builder.Property(row => row.ConfirmedUtc).HasColumnName("confirmed_utc");
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder
            .HasOne<ConversationEntry>()
            .WithMany()
            .HasForeignKey(row => row.ConversationId)
            .HasConstraintName("members_conversation_fkey")
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasOne<ParticipantEntry>()
            .WithMany()
            .HasForeignKey(row => row.ParticipantId)
            .HasConstraintName("members_participant_fkey")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(row => new { row.UserId, row.ParticipantId }).HasDatabaseName("members_participant");
    }
}
