using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Planning.Common.Persistence.Configurations;

internal sealed class AttachmentEntryConfiguration : IEntityTypeConfiguration<AttachmentEntry>
{
    public void Configure(EntityTypeBuilder<AttachmentEntry> builder)
    {
        builder.ToTable("attachments", "planning", table =>
        {
            table.HasCheckConstraint("attachments_kind", "owner_kind IN ('task', 'event', 'question')");
            table.HasCheckConstraint(
                "attachments_bytes_in_one_place",
                "(content IS NULL) <> (storage_key IS NULL)"
            );
        });
        builder.HasKey(row => row.Id).HasName("attachments_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.OwnerKind).HasColumnName("owner_kind").HasMaxLength(8);
        builder.Property(row => row.OwnerId).HasColumnName("owner_id");
        builder.Property(row => row.FileName).HasColumnName("file_name").HasMaxLength(255);
        builder.Property(row => row.ContentType).HasColumnName("content_type").HasMaxLength(255);
        builder.Property(row => row.SizeBytes).HasColumnName("size_bytes");
        builder.Property(row => row.Sha256).HasColumnName("sha256").HasMaxLength(64);
        builder.Property(row => row.StorageKey).HasColumnName("storage_key").HasMaxLength(300);
        builder.Property(row => row.Content).HasColumnName("content");
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.OwnerKind,
                row.OwnerId,
            })
            .HasDatabaseName("attachments_owner");
    }
}
