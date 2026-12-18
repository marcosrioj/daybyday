using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("audit", "security");
        builder.HasKey(entry => entry.Id).HasName("audit_pkey");
        builder.Property(entry => entry.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        builder
            .Property(entry => entry.OccurredUtc)
            .HasColumnName("occurred_utc")
            .HasDefaultValueSql("now()");
        builder.Property(entry => entry.Scope).HasColumnName("scope");
        builder.Property(entry => entry.Outcome).HasColumnName("outcome");
        builder.Property(entry => entry.Correlation).HasColumnName("correlation");
        builder.HasIndex(entry => entry.OccurredUtc).HasDatabaseName("audit_time");
    }
}
