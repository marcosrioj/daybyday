using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class OAuthRequestEntryConfiguration : IEntityTypeConfiguration<OAuthRequestEntry>
{
    public void Configure(EntityTypeBuilder<OAuthRequestEntry> builder)
    {
        builder.ToTable("oauth_requests", "security");
        builder.HasKey(row => row.Id).HasName("oauth_requests_pkey");
        builder.Property(row => row.Id).HasColumnName("id").HasMaxLength(64).ValueGeneratedNever();
        builder.Property(row => row.ClientId).HasColumnName("client_id").HasMaxLength(64);
        builder.Property(row => row.RedirectUri).HasColumnName("redirect_uri").HasMaxLength(512);
        builder.Property(row => row.Scopes).HasColumnName("scopes").HasMaxLength(256);
        builder.Property(row => row.State).HasColumnName("state").HasMaxLength(512);
        builder.Property(row => row.CodeChallenge).HasColumnName("code_challenge").HasMaxLength(64);
        builder.Property(row => row.Resource).HasColumnName("resource").HasMaxLength(256);
        builder.Property(row => row.ExpiresUtc).HasColumnName("expires_utc");
        builder.HasIndex(row => row.ExpiresUtc).HasDatabaseName("oauth_requests_expires");
    }
}
