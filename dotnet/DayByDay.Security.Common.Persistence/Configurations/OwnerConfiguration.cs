using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class OwnerConfiguration : IEntityTypeConfiguration<Owner>
{
    public void Configure(EntityTypeBuilder<Owner> builder)
    {
        builder.ToTable("owner", "security", table =>
            table.HasCheckConstraint("owner_singleton_check", "singleton")
        );
        builder.HasKey(owner => owner.Singleton).HasName("owner_pkey");
        builder
            .Property(owner => owner.Singleton)
            .HasColumnName("singleton")
            .HasDefaultValue(true)
            .ValueGeneratedNever();
        builder.Property(owner => owner.Envelope).HasColumnName("envelope").IsConcurrencyToken();
    }
}
