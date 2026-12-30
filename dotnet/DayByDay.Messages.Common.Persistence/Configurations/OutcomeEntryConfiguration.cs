using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class OutcomeEntryConfiguration : IEntityTypeConfiguration<OutcomeEntry>
{
    public void Configure(EntityTypeBuilder<OutcomeEntry> builder)
    {
        builder.ToTable("outcomes", "messages", table =>
        {
            table.HasCheckConstraint("outcomes_actor", "actor IN ('rule', 'ai', 'user', 'assistant')");
            table.HasCheckConstraint("outcomes_item_kind", "item_kind IN ('task', 'event')");
            table.HasCheckConstraint("outcomes_item", "(item_kind IS NULL) = (item_id IS NULL)");
        });
        builder.HasKey(row => new { row.MessageId, row.Stage }).HasName("outcomes_pkey");
        builder.Property(row => row.MessageId).HasColumnName("message_id");
        builder.Property(row => row.Stage).HasColumnName("stage").HasMaxLength(16);
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Status).HasColumnName("status").HasMaxLength(16);
        builder.Property(row => row.Actor).HasColumnName("actor").HasMaxLength(16);
        builder.Property(row => row.Agent).HasColumnName("agent").HasMaxLength(80);
        builder.Property(row => row.Reason).HasColumnName("reason").HasMaxLength(48);
        builder.Property(row => row.ItemKind).HasColumnName("item_kind").HasMaxLength(8);
        builder.Property(row => row.ItemId).HasColumnName("item_id").HasMaxLength(64);
        builder.Property(row => row.Prompt).HasColumnName("prompt").HasMaxLength(32);
        builder.Property(row => row.StartedUtc).HasColumnName("started_utc");
        builder.Property(row => row.FinishedUtc).HasColumnName("finished_utc");
        builder
            .HasOne<MessageEntry>()
            .WithMany()
            .HasForeignKey(row => row.MessageId)
            .HasConstraintName("outcomes_message_fkey")
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => new { row.UserId, row.StartedUtc }).HasDatabaseName("outcomes_time");
        builder
            .HasIndex(row => row.StartedUtc)
            .HasFilter("finished_utc IS NULL")
            .HasDatabaseName("outcomes_open");
    }
}
