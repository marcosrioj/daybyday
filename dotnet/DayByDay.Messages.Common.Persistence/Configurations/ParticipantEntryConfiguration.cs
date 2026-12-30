using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class ParticipantEntryConfiguration : IEntityTypeConfiguration<ParticipantEntry>
{
    public void Configure(EntityTypeBuilder<ParticipantEntry> builder)
    {
        builder.ToTable("participants", "messages", table =>
        {
            table.HasCheckConstraint("participants_channel", "channel IN ('sms', 'email')");
            table.HasCheckConstraint("participants_language", "language IN ('en', 'fr')");
        });
        builder.HasKey(row => row.Id).HasName("participants_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Channel).HasColumnName("channel").HasMaxLength(8);
        builder.Property(row => row.Name).HasColumnName("name").HasColumnType("text");
        builder.Property(row => row.Address).HasColumnName("address").HasColumnType("text");
        builder.Property(row => row.Digest).HasColumnName("digest").HasMaxLength(64);
        builder.Property(row => row.Language).HasColumnName("language").HasMaxLength(2);
        builder.Property(row => row.RemovedUtc).HasColumnName("removed_utc");
        builder.Property(row => row.BlockedUtc).HasColumnName("blocked_utc");
        builder.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.Channel,
                row.Digest,
            })
            .IsUnique()
            .HasFilter("removed_utc IS NULL")
            .HasDatabaseName("participants_address");
    }
}
