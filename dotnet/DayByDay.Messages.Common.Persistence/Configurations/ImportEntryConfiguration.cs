using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class ImportEntryConfiguration : IEntityTypeConfiguration<ImportEntry>
{
    public void Configure(EntityTypeBuilder<ImportEntry> builder)
    {
        builder.ToTable("imports", "messages", table =>
        {
            table.HasCheckConstraint(
                "imports_state",
                "state IN ('waiting', 'running', 'done', 'cancelled', 'failed')"
            );
            table.HasCheckConstraint("imports_phase", "phase IN ('messages', 'drafts', 'records')");
        });
        builder.HasKey(row => row.Id).HasName("imports_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.MailboxId).HasColumnName("mailbox_id");
        builder.Property(row => row.State).HasColumnName("state").HasMaxLength(16);
        builder.Property(row => row.Phase).HasColumnName("phase").HasMaxLength(16);
        builder.Property(row => row.SinceUtc).HasColumnName("since_utc");
        builder.Property(row => row.UntilUtc).HasColumnName("until_utc");
        builder.Property(row => row.Cursor).HasColumnName("cursor").HasColumnType("text");
        builder.Property(row => row.Found).HasColumnName("found");
        builder.Property(row => row.Saved).HasColumnName("saved");
        builder.Property(row => row.Known).HasColumnName("known");
        builder.Property(row => row.Skipped).HasColumnName("skipped");
        builder.Property(row => row.Missing).HasColumnName("missing");
        builder.Property(row => row.Linked).HasColumnName("linked");
        builder.Property(row => row.Failures).HasColumnName("failures");
        builder.Property(row => row.Error).HasColumnName("error").HasMaxLength(48);
        builder.Property(row => row.NextUtc).HasColumnName("next_utc");
        builder.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder.Property(row => row.FinishedUtc).HasColumnName("finished_utc");
        builder
            .HasOne<MailboxEntry>()
            .WithMany()
            .HasForeignKey(row => row.MailboxId)
            .HasConstraintName("imports_mailbox_fkey")
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasIndex(row => row.MailboxId)
            .IsUnique()
            .HasFilter("state IN ('waiting', 'running')")
            .HasDatabaseName("imports_active");
    }
}
