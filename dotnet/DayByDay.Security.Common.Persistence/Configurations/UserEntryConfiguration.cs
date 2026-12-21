using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class UserEntryConfiguration : IEntityTypeConfiguration<UserEntry>
{
    public void Configure(EntityTypeBuilder<UserEntry> builder)
    {
        builder.ToTable("users", "security");
        builder.HasKey(row => row.Id).HasName("users_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.GoogleSubject).HasColumnName("google_subject").HasMaxLength(255);
        builder.Property(row => row.Email).HasColumnName("email").HasMaxLength(320);
        builder.Property(row => row.Role).HasColumnName("role").HasMaxLength(8);
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.LastSeenUtc).HasColumnName("last_seen_utc");
        builder.Property(row => row.DisabledUtc).HasColumnName("disabled_utc");
        builder.HasIndex(row => row.GoogleSubject).IsUnique().HasDatabaseName("users_subject");
        builder.HasIndex(row => row.Email).IsUnique().HasDatabaseName("users_email");
    }
}
