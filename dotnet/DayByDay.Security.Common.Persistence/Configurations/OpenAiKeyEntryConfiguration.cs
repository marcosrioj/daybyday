using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class OpenAiKeyEntryConfiguration : IEntityTypeConfiguration<OpenAiKeyEntry>
{
    public void Configure(EntityTypeBuilder<OpenAiKeyEntry> builder)
    {
        builder.ToTable("openai_keys", "security");
        builder.HasKey(row => row.UserId).HasName("openai_keys_pkey");
        builder.Property(row => row.UserId).HasColumnName("user_id").ValueGeneratedNever();
        builder.Property(row => row.Payload).HasColumnName("payload").HasMaxLength(8192);
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
    }
}
