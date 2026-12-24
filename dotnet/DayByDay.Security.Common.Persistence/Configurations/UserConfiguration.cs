using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", "security", table =>
            table.HasCheckConstraint("users_role", "role IN ('admin', 'user')")
        );
        builder.HasKey(row => row.Id).HasName("users_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.Email).HasColumnName("email").HasMaxLength(320);
        builder.Property(row => row.Role).HasColumnName("role").HasMaxLength(8);
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.LastSeenUtc).HasColumnName("last_seen_utc");
        builder.Property(row => row.DisabledUtc).HasColumnName("disabled_utc");
        builder.Property(row => row.EncryptionKey).HasColumnName("encryption_key");
        builder.Property(row => row.KeyChangedUtc).HasColumnName("key_changed_utc");
        builder.HasIndex(row => row.Email).IsUnique().HasDatabaseName("users_email");
    }
}
