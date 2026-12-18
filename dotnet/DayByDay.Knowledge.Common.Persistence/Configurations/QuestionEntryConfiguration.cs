using DayByDay.Knowledge.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Knowledge.Common.Persistence.Configurations;

internal sealed class QuestionEntryConfiguration : IEntityTypeConfiguration<QuestionEntry>
{
    public void Configure(EntityTypeBuilder<QuestionEntry> builder)
    {
        builder.ToTable("questions", "knowledge");
        builder.HasKey(row => row.Id).HasName("questions_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.Question).HasColumnName("question").HasMaxLength(500);
        builder.Property(row => row.Answer).HasColumnName("answer").HasMaxLength(8000);
        builder.PrimitiveCollection(row => row.Tags).HasColumnName("tags").HasColumnType("text[]");
        builder.Property(row => row.Source).HasColumnName("source").HasMaxLength(8);
        builder.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder.HasIndex(row => row.Tags).HasMethod("gin").HasDatabaseName("questions_tags");
        builder.HasIndex(row => new { row.UpdatedUtc, row.Id }).HasDatabaseName("questions_updated");
    }
}
