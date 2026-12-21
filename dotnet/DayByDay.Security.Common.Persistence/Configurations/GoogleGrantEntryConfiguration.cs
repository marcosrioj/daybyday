using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class GoogleGrantEntryConfiguration : IEntityTypeConfiguration<GoogleGrantEntry>
{
    public void Configure(EntityTypeBuilder<GoogleGrantEntry> builder)
    {
        builder.ToTable("google_grants", "security");
        builder.HasKey(row => row.UserId).HasName("google_grants_pkey");
        builder.Property(row => row.UserId).HasColumnName("user_id").ValueGeneratedNever();
        builder.Property(row => row.Payload).HasColumnName("payload").HasMaxLength(16384);
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
    }
}
