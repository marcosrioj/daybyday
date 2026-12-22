using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class UserIdentityEntryConfiguration : IEntityTypeConfiguration<UserIdentityEntry>
{
    public void Configure(EntityTypeBuilder<UserIdentityEntry> builder)
    {
        builder.ToTable("user_identities", "security");
        builder.HasKey(row => new { row.Provider, row.Subject }).HasName("user_identities_pkey");
        builder.Property(row => row.Provider).HasColumnName("provider").HasMaxLength(16);
        builder.Property(row => row.Subject).HasColumnName("subject").HasMaxLength(255);
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(row => row.UserId)
            .HasConstraintName("user_identities_user_fkey")
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => row.UserId).HasDatabaseName("user_identities_user");
    }
}
