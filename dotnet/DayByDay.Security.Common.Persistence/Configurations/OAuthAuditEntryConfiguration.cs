using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class OAuthAuditEntryConfiguration : IEntityTypeConfiguration<OAuthAuditEntry>
{
    public void Configure(EntityTypeBuilder<OAuthAuditEntry> builder)
    {
        builder.ToTable("oauth_audit", "security");
        builder.HasKey(row => row.Id).HasName("oauth_audit_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.TimeUtc).HasColumnName("time_utc");
        builder.Property(row => row.Event).HasColumnName("event").HasMaxLength(32);
        builder.Property(row => row.ClientId).HasColumnName("client_id").HasMaxLength(64);
        builder.Property(row => row.GrantId).HasColumnName("grant_id");
        builder.Property(row => row.UserId).HasColumnName("user_id");
        builder.Property(row => row.Detail).HasColumnName("detail").HasMaxLength(64);
        builder.HasIndex(row => new { row.TimeUtc, row.Id }).HasDatabaseName("oauth_audit_time");
        builder
            .HasIndex(row => new
            {
                row.UserId,
                row.TimeUtc,
                row.Id,
            })
            .HasDatabaseName("oauth_audit_user");
    }
}
