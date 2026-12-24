using DayByDay.Knowledge.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Knowledge.Common.Persistence.Configurations;

internal sealed class QuestionVersionConfiguration : IEntityTypeConfiguration<QuestionVersionEntry>
{
    public void Configure(EntityTypeBuilder<QuestionVersionEntry> builder)
    {
        builder.ToTable("question_versions", "knowledge");
        builder.HasKey(row => row.Id).HasName("question_versions_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.QuestionId).HasColumnName("question_id");
        builder.Property(row => row.RecordVersion).HasColumnName("record_version");
        builder.Property(row => row.Operation).HasColumnName("operation").HasMaxLength(8);
        builder.Property(row => row.OperationId).HasColumnName("operation_id");
        builder.Property(row => row.Source).HasColumnName("source").HasMaxLength(8);
        builder.Property(row => row.Agent).HasColumnName("agent").HasMaxLength(80);
        // The JSON of a question before and after, encrypted for a user with a key.
        builder.Property(row => row.BeforeJson).HasColumnName("before_json").HasColumnType("text");
        builder.Property(row => row.AfterJson).HasColumnName("after_json").HasColumnType("text");
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UndoneUtc).HasColumnName("undone_utc");
        builder.ToTable(table =>
            table.HasCheckConstraint(
                "question_versions_operation",
                "operation IN ('create', 'update', 'delete')"
            )
        );
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.QuestionId,
                row.CreatedUtc,
            })
            .HasDatabaseName("question_versions_question");
        builder.HasIndex(row => row.OperationId).HasDatabaseName("question_versions_operation_id");
        builder
            .HasIndex(row => new { row.UserId, row.CreatedUtc })
            .HasDatabaseName("question_versions_created");
    }
}
