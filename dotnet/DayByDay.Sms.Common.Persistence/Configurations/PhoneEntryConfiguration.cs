using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Sms.Common.Persistence.Configurations;

internal sealed class PhoneEntryConfiguration : IEntityTypeConfiguration<PhoneEntry>
{
    public void Configure(EntityTypeBuilder<PhoneEntry> builder)
    {
        builder.ToTable("phones", "sms", table =>
        {
            table.HasCheckConstraint(
                "phones_minutes",
                "quiet_from BETWEEN 0 AND 1439 AND quiet_to BETWEEN 0 AND 1439 AND day_minute BETWEEN 0 AND 1439"
            );
            table.HasCheckConstraint("phones_lead", "lead_minutes BETWEEN 0 AND 20160");
        });
        builder.HasKey(row => row.Id).HasName("phones_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Provider).HasColumnName("provider").HasMaxLength(16);
        builder.Property(row => row.Number).HasColumnName("number").HasColumnType("text");
        builder.Property(row => row.Digest).HasColumnName("digest").HasMaxLength(64);
        builder.Property(row => row.SenderName).HasColumnName("sender_name").HasColumnType("text");
        builder.Property(row => row.Zone).HasColumnName("zone").HasMaxLength(64);
        builder.Property(row => row.QuietFrom).HasColumnName("quiet_from");
        builder.Property(row => row.QuietTo).HasColumnName("quiet_to");
        builder.Property(row => row.DayMinute).HasColumnName("day_minute");
        builder.Property(row => row.LeadMinutes).HasColumnName("lead_minutes");
        builder.Property(row => row.Reminders).HasColumnName("reminders");
        builder.Property(row => row.Commands).HasColumnName("commands");
        builder.Property(row => row.Forwarding).HasColumnName("forwarding");
        builder.Property(row => row.Previews).HasColumnName("previews");
        builder.Property(row => row.Reading).HasColumnName("reading");
        builder.Property(row => row.Sorting).HasColumnName("sorting");
        builder.Property(row => row.PausedUtc).HasColumnName("paused_utc");
        builder.Property(row => row.VerifiedUtc).HasColumnName("verified_utc");
        builder.Property(row => row.RevokedUtc).HasColumnName("revoked_utc");
        builder.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder
            .HasIndex(row => row.UserId)
            .IsUnique()
            .HasFilter("revoked_utc IS NULL")
            .HasDatabaseName("phones_user_active");
        builder.HasIndex(row => row.Digest).HasDatabaseName("phones_digest");
    }
}
