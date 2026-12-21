using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class OAuthCodeEntryConfiguration : IEntityTypeConfiguration<OAuthCodeEntry>
{
    public void Configure(EntityTypeBuilder<OAuthCodeEntry> builder)
    {
        builder.ToTable("oauth_codes", "security");
        builder.HasKey(row => row.CodeHash).HasName("oauth_codes_pkey");
        builder
            .Property(row => row.CodeHash)
            .HasColumnName("code_hash")
            .HasMaxLength(64)
            .ValueGeneratedNever();
        builder.Property(row => row.GrantId).HasColumnName("grant_id");
        builder.Property(row => row.ClientId).HasColumnName("client_id").HasMaxLength(64);
        builder.Property(row => row.RedirectUri).HasColumnName("redirect_uri").HasMaxLength(512);
        builder.Property(row => row.CodeChallenge).HasColumnName("code_challenge").HasMaxLength(64);
        builder.Property(row => row.ExpiresUtc).HasColumnName("expires_utc");
        builder.Property(row => row.UsedUtc).HasColumnName("used_utc");
        builder
            .HasOne<OAuthGrantEntry>()
            .WithMany()
            .HasForeignKey(row => row.GrantId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("oauth_codes_grant_fk");
        builder.HasIndex(row => row.GrantId).HasDatabaseName("oauth_codes_grant");
    }
}
