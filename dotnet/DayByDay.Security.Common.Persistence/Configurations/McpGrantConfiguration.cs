using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class McpGrantConfiguration : IEntityTypeConfiguration<McpGrant>
{
    public void Configure(EntityTypeBuilder<McpGrant> builder)
    {
        builder.ToTable("mcp_grants", "security", table =>
            table.HasCheckConstraint("mcp_grants_singleton_check", "singleton")
        );
        builder.HasKey(grant => grant.Singleton).HasName("mcp_grants_pkey");
        builder
            .Property(grant => grant.Singleton)
            .HasColumnName("singleton")
            .HasDefaultValue(true)
            .ValueGeneratedNever();
        builder.Property(grant => grant.GrantData).HasColumnName("grant_data");
    }
}
