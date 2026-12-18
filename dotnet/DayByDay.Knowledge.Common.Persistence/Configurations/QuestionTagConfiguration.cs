using DayByDay.Knowledge.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Knowledge.Common.Persistence.Configurations;

internal sealed class QuestionTagConfiguration : IEntityTypeConfiguration<QuestionTag>
{
    public void Configure(EntityTypeBuilder<QuestionTag> builder)
    {
        builder.ToTable("question_tags", "knowledge");
        builder.HasKey(link => new { link.QuestionId, link.TagId }).HasName("question_tags_pkey");
        builder.Property(link => link.QuestionId).HasColumnName("question_id");
        builder.Property(link => link.TagId).HasColumnName("tag_id");
        builder.Property(link => link.Position).HasColumnName("position");
        builder
            .HasIndex(link => new { link.QuestionId, link.Position })
            .IsUnique()
            .HasDatabaseName("question_tags_order");
        builder.HasIndex(link => link.TagId).HasDatabaseName("question_tags_tag");

        builder
            .HasOne(link => link.Question)
            .WithMany(question => question.QuestionTags)
            .HasForeignKey(link => link.QuestionId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("question_tags_question_fk");
        builder
            .HasOne(link => link.Tag)
            .WithMany(tag => tag.QuestionTags)
            .HasForeignKey(link => link.TagId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("question_tags_tag_fk");
    }
}
