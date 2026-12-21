using DayByDay.Knowledge.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Knowledge.Common.Persistence.Configurations;

internal sealed class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    public void Configure(EntityTypeBuilder<Tag> builder)
    {
        builder.ToTable("tags", "knowledge");
        builder.HasKey(tag => tag.Id).HasName("tags_pkey");
        builder.Property(tag => tag.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(tag => tag.UserId).HasColumnName("user_id");
        builder.Property(tag => tag.Name).HasColumnName("name").HasMaxLength(48);
        builder.HasIndex(tag => new { tag.UserId, tag.Name }).IsUnique().HasDatabaseName("tags_name");
    }
}
