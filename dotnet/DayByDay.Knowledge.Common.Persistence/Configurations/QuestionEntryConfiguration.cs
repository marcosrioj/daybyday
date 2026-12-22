using DayByDay.Common.EntityFramework.Core.Text;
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
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Question).HasColumnName("question").HasMaxLength(500);
        builder.Property(row => row.Answer).HasColumnName("answer").HasMaxLength(8000);
        // Stored copies without accents. The database keeps them current, so a search that ignores accents
        // reads a column instead of translating every row. No code writes them and no backup carries them.
        builder
            .Property<string>(QuestionSearch.Question)
            .HasColumnName("question_folded")
            .HasComputedColumnSql(AccentFold.ColumnSql("question"), stored: true);
        builder
            .Property<string?>(QuestionSearch.Answer)
            .HasColumnName("answer_folded")
            .HasComputedColumnSql(AccentFold.ColumnSql("answer"), stored: true);
        builder.Property(row => row.Source).HasColumnName("source").HasMaxLength(8);
        builder.Property(row => row.Agent).HasColumnName("agent").HasMaxLength(80);
        builder.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.UpdatedUtc,
                row.Id,
            })
            .HasDatabaseName("questions_updated");
    }
}
