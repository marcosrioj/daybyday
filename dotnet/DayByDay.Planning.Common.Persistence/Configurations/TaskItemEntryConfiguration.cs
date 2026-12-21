using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Planning.Common.Persistence.Configurations;

internal sealed class TaskItemEntryConfiguration : IEntityTypeConfiguration<TaskItemEntry>
{
    public void Configure(EntityTypeBuilder<TaskItemEntry> builder)
    {
        builder.ToTable("task_items", "planning");
        builder.HasKey(row => row.Id).HasName("task_items_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.TaskId).HasColumnName("task_id");
        builder.Property(row => row.NaturalKey).HasColumnName("natural_key").HasMaxLength(200);
        builder.Property(row => row.Text).HasColumnName("text").HasMaxLength(2000);
        builder.Property(row => row.Checked).HasColumnName("checked");
        builder.Property(row => row.CheckedUtc).HasColumnName("checked_utc");
        builder.Property(row => row.Position).HasColumnName("position");
        builder.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder
            .HasOne<TaskEntry>()
            .WithMany()
            .HasForeignKey(row => row.TaskId)
            .HasConstraintName("task_items_task_fkey")
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasIndex(row => new { row.TaskId, row.NaturalKey })
            .IsUnique()
            .HasFilter("natural_key IS NOT NULL")
            .HasDatabaseName("task_items_key");
        builder.HasIndex(row => new { row.TaskId, row.Position }).HasDatabaseName("task_items_order");
    }
}
