using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class AssignmentEntryConfiguration : IEntityTypeConfiguration<AssignmentEntry>
{
    public void Configure(EntityTypeBuilder<AssignmentEntry> builder)
    {
        builder.ToTable("assignments", "messages");
        builder.HasKey(row => row.Id).HasName("assignments_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.LineId).HasColumnName("line_id");
        builder.Property(row => row.Generation).HasColumnName("generation");
        builder.Property(row => row.SuspendedUtc).HasColumnName("suspended_utc");
        builder.Property(row => row.EndedUtc).HasColumnName("ended_utc");
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder
            .HasOne<LineEntry>()
            .WithMany()
            .HasForeignKey(row => row.LineId)
            .HasConstraintName("assignments_line_fkey")
            .OnDelete(DeleteBehavior.Restrict);
        // One user for a number and one number for a user, also when two admins act at the same time.
        builder
            .HasIndex(row => row.LineId)
            .IsUnique()
            .HasFilter("ended_utc IS NULL")
            .HasDatabaseName("assignments_line_open");
        builder
            .HasIndex(row => row.UserId)
            .IsUnique()
            .HasFilter("ended_utc IS NULL")
            .HasDatabaseName("assignments_user_open");
        builder
            .HasIndex(row => new { row.LineId, row.Generation })
            .IsUnique()
            .HasDatabaseName("assignments_generation");
    }
}
