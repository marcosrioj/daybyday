using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class TransitionEntryConfiguration : IEntityTypeConfiguration<TransitionEntry>
{
    public void Configure(EntityTypeBuilder<TransitionEntry> builder)
    {
        builder.ToTable("transitions", "messages", table =>
        {
            table.HasCheckConstraint("transitions_source", "source IN ('request', 'callback', 'check')");
        });
        builder.HasKey(row => row.Id).HasName("transitions_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.AttemptId).HasColumnName("attempt_id");
        builder.Property(row => row.Status).HasColumnName("status").HasMaxLength(16);
        builder.Property(row => row.Source).HasColumnName("source").HasMaxLength(16);
        builder.Property(row => row.ErrorCode).HasColumnName("error_code");
        builder.Property(row => row.TimeUtc).HasColumnName("time_utc");
        builder
            .HasOne<AttemptEntry>()
            .WithMany()
            .HasForeignKey(row => row.AttemptId)
            .HasConstraintName("transitions_attempt_fkey")
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasIndex(row => new { row.AttemptId, row.Status })
            .IsUnique()
            .HasDatabaseName("transitions_status");
    }
}
