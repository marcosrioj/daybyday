using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class IntegrationEntryConfiguration : IEntityTypeConfiguration<IntegrationEntry>
{
    public void Configure(EntityTypeBuilder<IntegrationEntry> builder)
    {
        builder.ToTable("integrations", "security");
        builder.HasKey(row => new { row.UserId, row.Provider }).HasName("integrations_pkey");
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Provider).HasColumnName("provider").HasMaxLength(16);
        builder.Property(row => row.Subject).HasColumnName("subject").HasMaxLength(255);
        builder.Property(row => row.Email).HasColumnName("email").HasMaxLength(320);
        builder.Property(row => row.Payload).HasColumnName("payload").HasMaxLength(16384);
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder
            .HasIndex(row => new { row.Provider, row.Subject })
            .IsUnique()
            .HasDatabaseName("integrations_subject");
        builder.HasIndex(row => new { row.Provider, row.Email }).HasDatabaseName("integrations_email");
    }
}
