using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class OAuthTokenEntryConfiguration : IEntityTypeConfiguration<OAuthTokenEntry>
{
    public void Configure(EntityTypeBuilder<OAuthTokenEntry> builder)
    {
        builder.ToTable("oauth_tokens", "security");
        builder.HasKey(row => row.TokenHash).HasName("oauth_tokens_pkey");
        builder
            .Property(row => row.TokenHash)
            .HasColumnName("token_hash")
            .HasMaxLength(64)
            .ValueGeneratedNever();
        builder.Property(row => row.Kind).HasColumnName("kind").HasMaxLength(8);
        builder.Property(row => row.GrantId).HasColumnName("grant_id");
        builder.Property(row => row.Scopes).HasColumnName("scopes").HasMaxLength(256);
        builder.Property(row => row.ExpiresUtc).HasColumnName("expires_utc");
        builder.Property(row => row.UsedUtc).HasColumnName("used_utc");
        builder
            .HasOne<OAuthGrantEntry>()
            .WithMany()
            .HasForeignKey(row => row.GrantId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("oauth_tokens_grant_fk");
        builder.HasIndex(row => row.GrantId).HasDatabaseName("oauth_tokens_grant");
        builder.HasIndex(row => row.ExpiresUtc).HasDatabaseName("oauth_tokens_expires");
    }
}
