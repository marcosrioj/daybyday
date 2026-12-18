using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Planning.Common.Persistence.Configurations;

internal sealed class ItemConfiguration : IEntityTypeConfiguration<Item>
{
    public void Configure(EntityTypeBuilder<Item> builder)
    {
        builder.ToTable("items", "planning", table =>
            table.HasCheckConstraint("items_version_check", "version > 0")
        );
        builder.HasKey(item => item.Id).HasName("items_pkey");
        builder.Property(item => item.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(item => item.Version).HasColumnName("version").IsConcurrencyToken();
        builder.Property(item => item.CreatedUtc).HasColumnName("created_utc");
        builder.Property(item => item.Payload).HasColumnName("payload");
        builder
            .HasIndex(item => new { item.CreatedUtc, item.Id })
            .IsDescending(true, false)
            .HasDatabaseName("item_page");
    }
}
