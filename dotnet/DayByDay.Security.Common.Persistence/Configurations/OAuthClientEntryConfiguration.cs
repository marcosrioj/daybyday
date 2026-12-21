using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class OAuthClientEntryConfiguration : IEntityTypeConfiguration<OAuthClientEntry>
{
    public void Configure(EntityTypeBuilder<OAuthClientEntry> builder)
    {
        builder.ToTable("oauth_clients", "security");
        builder.HasKey(row => row.Id).HasName("oauth_clients_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.ClientId).HasColumnName("client_id").HasMaxLength(64);
        builder.Property(row => row.Name).HasColumnName("name").HasMaxLength(80);
        builder
            .Property(row => row.RedirectUrisJson)
            .HasColumnName("redirect_uris_json")
            .HasColumnType("text");
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.LastUsedUtc).HasColumnName("last_used_utc");
        builder.HasIndex(row => row.ClientId).IsUnique().HasDatabaseName("oauth_clients_client_id");
    }
}
