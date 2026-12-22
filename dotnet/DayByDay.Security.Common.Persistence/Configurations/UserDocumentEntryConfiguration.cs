using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class UserDocumentEntryConfiguration : IEntityTypeConfiguration<UserDocumentEntry>
{
    public void Configure(EntityTypeBuilder<UserDocumentEntry> builder)
    {
        builder.ToTable("user_documents", "security", table =>
            table.HasCheckConstraint("user_documents_size", "char_length(content) <= 1048576")
        );
        builder.HasKey(row => new { row.UserId, row.Name }).HasName("user_documents_pkey");
        builder.Property(row => row.UserId).HasColumnName("user_id").ValueGeneratedNever();
        builder.Property(row => row.Name).HasColumnName("name").HasMaxLength(64);
        builder.Property(row => row.Content).HasColumnName("content").HasColumnType("text");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
    }
}
