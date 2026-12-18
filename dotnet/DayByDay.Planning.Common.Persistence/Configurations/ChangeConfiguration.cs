using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Planning.Common.Persistence.Configurations;

internal sealed class ChangeConfiguration : IEntityTypeConfiguration<Change>
{
    public void Configure(EntityTypeBuilder<Change> builder)
    {
        builder.ToTable("outbox", "planning");
        builder.HasKey(change => change.Id).HasName("outbox_pkey");
        builder.Property(change => change.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(change => change.ItemId).HasColumnName("item_id");
        builder
            .Property<DateTimeOffset?>("CreatedUtc")
            .HasColumnName("created_utc")
            .HasDefaultValueSql("now()");
        builder.HasIndex(change => change.ItemId).HasDatabaseName("outbox_item_id");
        builder
            .HasOne<Item>()
            .WithMany()
            .HasForeignKey(change => change.ItemId)
            .HasConstraintName("outbox_item_id_fkey")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
