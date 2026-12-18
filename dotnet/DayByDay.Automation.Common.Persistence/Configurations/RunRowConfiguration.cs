using DayByDay.Automation.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Automation.Common.Persistence.Configurations;

internal sealed class RunRowConfiguration : IEntityTypeConfiguration<RunRow>
{
    public void Configure(EntityTypeBuilder<RunRow> builder)
    {
        builder.ToTable("runs", "automation");
        builder.HasKey(row => row.Id).HasName("runs_pkey");
        builder
            .HasAlternateKey(row => new { row.RoutineId, row.ScheduledUtc })
            .HasName("runs_routine_id_scheduled_utc_key");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.RoutineId).HasColumnName("routine_id");
        builder.Property(row => row.ScheduledUtc).HasColumnName("scheduled_utc");
        builder.Property(row => row.FinishedUtc).HasColumnName("finished_utc");
        builder.Property(row => row.Status).HasColumnName("status").IsConcurrencyToken();
        builder.Property(row => row.Ticket).HasColumnName("request");
        builder.Property(row => row.Result).HasColumnName("summary");
        builder
            .HasOne<RoutineRow>()
            .WithMany()
            .HasForeignKey(row => row.RoutineId)
            .HasConstraintName("runs_routine_id_fkey")
            .OnDelete(DeleteBehavior.NoAction);
        builder
            .HasIndex(row => new { row.ScheduledUtc, row.Id })
            .IsDescending(true, false)
            .HasDatabaseName("run_page");
        builder.HasIndex(row => new { row.Status, row.ScheduledUtc }).HasDatabaseName("pending_runs");
    }
}
