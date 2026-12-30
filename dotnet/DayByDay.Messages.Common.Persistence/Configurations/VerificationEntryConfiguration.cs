using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class VerificationEntryConfiguration : IEntityTypeConfiguration<VerificationEntry>
{
    public void Configure(EntityTypeBuilder<VerificationEntry> builder)
    {
        builder.ToTable("verifications", "messages", table =>
        {
            table.HasCheckConstraint(
                "verifications_state",
                "state IN ('pending', 'approved', 'failed', 'replaced')"
            );
        });
        builder.HasKey(row => row.Id).HasName("verifications_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Provider).HasColumnName("provider").HasMaxLength(16);
        builder.Property(row => row.Number).HasColumnName("number").HasColumnType("text");
        builder.Property(row => row.Digest).HasColumnName("digest").HasMaxLength(64);
        builder.Property(row => row.Reference).HasColumnName("reference").HasMaxLength(34);
        builder.Property(row => row.State).HasColumnName("state").HasMaxLength(16);
        builder.Property(row => row.Checks).HasColumnName("checks");
        builder.Property(row => row.Sends).HasColumnName("sends");
        builder.Property(row => row.SentUtc).HasColumnName("sent_utc");
        builder.Property(row => row.ExpiresUtc).HasColumnName("expires_utc");
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.FinishedUtc).HasColumnName("finished_utc");
        // One open request for a user. A new one replaces it.
        builder
            .HasIndex(row => row.UserId)
            .IsUnique()
            .HasFilter("state = 'pending'")
            .HasDatabaseName("verifications_user_open");
        builder.HasIndex(row => row.CreatedUtc).HasDatabaseName("verifications_time");
    }
}
