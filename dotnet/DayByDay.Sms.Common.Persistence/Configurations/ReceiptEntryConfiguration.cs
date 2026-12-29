using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Sms.Common.Persistence.Configurations;

internal sealed class ReceiptEntryConfiguration : IEntityTypeConfiguration<ReceiptEntry>
{
    public void Configure(EntityTypeBuilder<ReceiptEntry> builder)
    {
        builder.ToTable("receipts", "sms", table =>
        {
            table.HasCheckConstraint("receipts_state", "state IN ('waiting', 'done', 'dropped')");
            table.HasCheckConstraint("receipts_control", "control IN ('stop', 'start', 'help')");
            table.HasCheckConstraint("receipts_owner", "user_id IS NOT NULL OR payload IS NULL");
        });
        builder.HasKey(row => row.Id).HasName("receipts_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.AssignmentId).HasColumnName("assignment_id");
        builder.Property(row => row.Provider).HasColumnName("provider").HasMaxLength(16);
        builder.Property(row => row.Account).HasColumnName("account").HasMaxLength(34);
        builder.Property(row => row.MessageSid).HasColumnName("message_sid").HasMaxLength(34);
        builder.Property(row => row.LineId).HasColumnName("line_id");
        builder.Property(row => row.Sender).HasColumnName("sender").HasMaxLength(64);
        builder.Property(row => row.Control).HasColumnName("control").HasMaxLength(8);
        builder.Property(row => row.Payload).HasColumnName("payload");
        builder.Property(row => row.Segments).HasColumnName("segments");
        builder.Property(row => row.State).HasColumnName("state").HasMaxLength(16);
        builder.Property(row => row.Outcome).HasColumnName("outcome").HasMaxLength(32);
        builder.Property(row => row.Attempts).HasColumnName("attempts");
        builder.Property(row => row.NextAttemptUtc).HasColumnName("next_attempt_utc");
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.FinishedUtc).HasColumnName("finished_utc");
        // The provider delivers a message again when it is not sure. It counts once.
        builder
            .HasIndex(row => new
            {
                row.Provider,
                row.Account,
                row.MessageSid,
            })
            .IsUnique()
            .HasDatabaseName("receipts_message");
        builder.HasIndex(row => new { row.State, row.NextAttemptUtc }).HasDatabaseName("receipts_waiting");
        builder.HasIndex(row => row.UserId).HasDatabaseName("receipts_user");
        builder.HasIndex(row => row.CreatedUtc).HasDatabaseName("receipts_time");
    }
}
