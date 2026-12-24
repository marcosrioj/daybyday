using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class ActivityEntryConfiguration : IEntityTypeConfiguration<ActivityEntry>
{
    public void Configure(EntityTypeBuilder<ActivityEntry> builder)
    {
        builder.ToTable("activity", "security");
        builder.HasKey(row => row.Id).HasName("activity_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.InteractionId).HasColumnName("interaction_id");
        builder.Property(row => row.Source).HasColumnName("source").HasMaxLength(16);
        builder.Property(row => row.Agent).HasColumnName("agent").HasMaxLength(80);
        builder.Property(row => row.Action).HasColumnName("action").HasMaxLength(64);
        builder.Property(row => row.Status).HasColumnName("status").HasMaxLength(16);
        builder.Property(row => row.Target).HasColumnName("target").HasMaxLength(2048);
        // Both are encrypted for a user with a key, see ActivityCipher. An encrypted text is longer than its rule allows.
        builder.Property(row => row.Detail).HasColumnName("detail").HasColumnType("text");
        builder.Property(row => row.ChangesJson).HasColumnName("changes_json").HasColumnType("text");
        builder.Property(row => row.Outcome).HasColumnName("outcome").HasMaxLength(256);
        builder.Property(row => row.StartedUtc).HasColumnName("started_utc");
        builder.Property(row => row.FinishedUtc).HasColumnName("finished_utc");
        builder
            .HasOne<ActivityEntry>()
            .WithMany()
            .HasForeignKey(row => row.InteractionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("activity_interaction_fk");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.StartedUtc,
                row.Id,
            })
            .HasDatabaseName("activity_time");
        builder.HasIndex(row => row.InteractionId).HasDatabaseName("activity_interaction");
    }
}
