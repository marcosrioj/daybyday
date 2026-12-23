using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class OAuthGrantEntryConfiguration : IEntityTypeConfiguration<OAuthGrantEntry>
{
    public void Configure(EntityTypeBuilder<OAuthGrantEntry> builder)
    {
        builder.ToTable("oauth_grants", "security");
        builder.HasKey(row => row.Id).HasName("oauth_grants_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.ClientId).HasColumnName("client_id").HasMaxLength(64);
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Scopes).HasColumnName("scopes").HasMaxLength(256);
        builder.Property(row => row.Resource).HasColumnName("resource").HasMaxLength(256);
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.LastUsedUtc).HasColumnName("last_used_utc");
        builder.Property(row => row.RevokedUtc).HasColumnName("revoked_utc");
        builder.Property(row => row.CentralMemory).HasColumnName("central_memory");
        builder.Property(row => row.CentralMemoryAskedUtc).HasColumnName("central_memory_asked_utc");
        builder.HasIndex(row => new { row.UserId, row.CreatedUtc }).HasDatabaseName("oauth_grants_user");
    }
}
