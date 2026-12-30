using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class MailboxEntryConfiguration : IEntityTypeConfiguration<MailboxEntry>
{
    public void Configure(EntityTypeBuilder<MailboxEntry> builder)
    {
        builder.ToTable("mailboxes", "messages", table =>
        {
            table.HasCheckConstraint("mailboxes_kept", "(kept_utc IS NULL) = (kept_notice IS NULL)");
        });
        builder.HasKey(row => row.Id).HasName("mailboxes_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Provider).HasColumnName("provider").HasMaxLength(16);
        builder.Property(row => row.Address).HasColumnName("address").HasMaxLength(320);
        builder.Property(row => row.KeptUtc).HasColumnName("kept_utc");
        builder.Property(row => row.KeptNotice).HasColumnName("kept_notice").HasMaxLength(16);
        builder.Property(row => row.WatchedUntilUtc).HasColumnName("watched_until_utc");
        builder.Property(row => row.Position).HasColumnName("position").HasColumnType("text");
        builder.Property(row => row.CheckUtc).HasColumnName("check_utc");
        builder.Property(row => row.CheckedUtc).HasColumnName("checked_utc");
        builder.Property(row => row.Checked).HasColumnName("checked");
        builder.Property(row => row.Skipped).HasColumnName("skipped");
        builder.Property(row => row.Ignored).HasColumnName("ignored");
        builder.Property(row => row.Created).HasColumnName("created");
        builder.Property(row => row.Failed).HasColumnName("failed");
        builder.Property(row => row.Error).HasColumnName("error").HasMaxLength(48);
        builder.Property(row => row.DisconnectedUtc).HasColumnName("disconnected_utc");
        builder.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.Provider,
                row.Address,
            })
            .IsUnique()
            .HasDatabaseName("mailboxes_address");
        builder
            .HasIndex(row => row.CheckUtc)
            .HasFilter("check_utc IS NOT NULL")
            .HasDatabaseName("mailboxes_check");
    }
}
