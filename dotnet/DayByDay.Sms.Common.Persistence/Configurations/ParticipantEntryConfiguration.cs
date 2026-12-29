using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Sms.Common.Persistence.Configurations;

internal sealed class ParticipantEntryConfiguration : IEntityTypeConfiguration<ParticipantEntry>
{
    public void Configure(EntityTypeBuilder<ParticipantEntry> builder)
    {
        builder.ToTable("participants", "sms", table =>
        {
            table.HasCheckConstraint("participants_language", "language IN ('en', 'fr')");
        });
        builder.HasKey(row => row.Id).HasName("participants_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Name).HasColumnName("name").HasColumnType("text");
        builder.Property(row => row.Number).HasColumnName("number").HasColumnType("text");
        builder.Property(row => row.Digest).HasColumnName("digest").HasMaxLength(64);
        builder.Property(row => row.Language).HasColumnName("language").HasMaxLength(2);
        builder.Property(row => row.RemovedUtc).HasColumnName("removed_utc");
        builder.Property(row => row.BlockedUtc).HasColumnName("blocked_utc");
        builder.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder
            .HasIndex(row => new { row.UserId, row.Digest })
            .IsUnique()
            .HasFilter("removed_utc IS NULL")
            .HasDatabaseName("participants_phone");
    }
}
