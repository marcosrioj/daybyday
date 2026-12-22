using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Planning.Common.Persistence.Configurations;

internal sealed class SyncCursorEntryConfiguration : IEntityTypeConfiguration<SyncCursorEntry>
{
    public void Configure(EntityTypeBuilder<SyncCursorEntry> builder)
    {
        builder.ToTable("sync_cursors", "planning");
        builder
            .HasKey(row => new
            {
                row.UserId,
                row.Provider,
                row.Name,
            })
            .HasName("sync_cursors_pkey");
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Provider).HasColumnName("provider").HasMaxLength(16);
        builder.Property(row => row.Name).HasColumnName("name").HasMaxLength(64);
        builder.Property(row => row.Value).HasColumnName("value").HasMaxLength(2048);
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
    }
}
