using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Planning.Common.Persistence.Configurations;

internal sealed class SyncChannelEntryConfiguration : IEntityTypeConfiguration<SyncChannelEntry>
{
    public void Configure(EntityTypeBuilder<SyncChannelEntry> builder)
    {
        builder.ToTable("sync_channels", "planning");
        builder.HasKey(row => row.Id).HasName("sync_channels_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Provider).HasColumnName("provider").HasMaxLength(16);
        builder.Property(row => row.ResourceId).HasColumnName("resource_id").HasMaxLength(256);
        builder.Property(row => row.TokenHash).HasColumnName("token_hash").HasMaxLength(64);
        builder.Property(row => row.ExpiresUtc).HasColumnName("expires_utc");
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.HasIndex(row => new { row.UserId, row.ExpiresUtc }).HasDatabaseName("sync_channels_expiry");
    }
}
