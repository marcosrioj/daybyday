using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class ConsentEntryConfiguration : IEntityTypeConfiguration<ConsentEntry>
{
    public void Configure(EntityTypeBuilder<ConsentEntry> builder)
    {
        builder.ToTable("consents", "messages", table =>
        {
            table.HasCheckConstraint(
                "consents_purpose",
                "purpose IN ('verification', 'reminders', 'commands', 'forwarding', 'previews', 'responsibility', 'appointments')"
            );
            table.HasCheckConstraint(
                "consents_method",
                "method IN ('web', 'form', 'email', 'message', 'reply', 'spoken')"
            );
            table.HasCheckConstraint("consents_written", "NOT granted OR method <> 'spoken'");
        });
        builder.HasKey(row => row.Id).HasName("consents_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.ParticipantId).HasColumnName("participant_id");
        builder.Property(row => row.Recipient).HasColumnName("recipient").HasMaxLength(64);
        builder.Property(row => row.LineId).HasColumnName("line_id");
        builder.Property(row => row.Generation).HasColumnName("generation");
        builder.Property(row => row.Purpose).HasColumnName("purpose").HasMaxLength(16);
        builder.Property(row => row.Granted).HasColumnName("granted");
        builder.Property(row => row.Method).HasColumnName("method").HasMaxLength(16);
        builder.Property(row => row.Evidence).HasColumnName("evidence").HasColumnType("text");
        builder.Property(row => row.Notice).HasColumnName("notice").HasMaxLength(16);
        builder.Property(row => row.ObtainedUtc).HasColumnName("obtained_utc");
        builder.Property(row => row.RecordedUtc).HasColumnName("recorded_utc");
        builder
            .HasOne<ParticipantEntry>()
            .WithMany()
            .HasForeignKey(row => row.ParticipantId)
            .HasConstraintName("consents_participant_fkey")
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.Recipient,
                row.Purpose,
                row.RecordedUtc,
            })
            .HasDatabaseName("consents_latest");
    }
}
