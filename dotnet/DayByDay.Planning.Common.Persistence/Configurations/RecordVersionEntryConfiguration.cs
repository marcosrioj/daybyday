using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Planning.Common.Persistence.Configurations;

internal sealed class RecordVersionEntryConfiguration : IEntityTypeConfiguration<RecordVersionEntry>
{
    public void Configure(EntityTypeBuilder<RecordVersionEntry> builder)
    {
        builder.ToTable("record_versions", "planning", table =>
            table.HasCheckConstraint("record_versions_kind", "kind IN ('task', 'event', 'question')")
        );
        builder.HasKey(row => row.Id).HasName("record_versions_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Kind).HasColumnName("kind").HasMaxLength(8);
        builder.Property(row => row.RecordId).HasColumnName("record_id");
        builder.Property(row => row.RecordVersion).HasColumnName("record_version");
        builder.Property(row => row.Operation).HasColumnName("operation").HasMaxLength(16);
        builder.Property(row => row.OperationId).HasColumnName("operation_id");
        builder.Property(row => row.Source).HasColumnName("source").HasMaxLength(8);
        builder.Property(row => row.Agent).HasColumnName("agent").HasMaxLength(80);
        builder.Property(row => row.BeforeJson).HasColumnName("before_json").HasColumnType("jsonb");
        builder.Property(row => row.AfterJson).HasColumnName("after_json").HasColumnType("jsonb");
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UndoneUtc).HasColumnName("undone_utc");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.Kind,
                row.RecordId,
                row.RecordVersion,
            })
            .IsUnique()
            .HasDatabaseName("record_versions_record");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.CreatedUtc,
                row.Id,
            })
            .HasDatabaseName("record_versions_time");
        builder.HasIndex(row => row.OperationId).HasDatabaseName("record_versions_operation");
    }
}
