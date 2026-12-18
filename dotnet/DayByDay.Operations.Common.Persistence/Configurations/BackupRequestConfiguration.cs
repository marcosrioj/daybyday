using DayByDay.Operations.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Operations.Common.Persistence.Configurations;

internal sealed class BackupRequestConfiguration : IEntityTypeConfiguration<BackupRequest>
{
    public void Configure(EntityTypeBuilder<BackupRequest> builder)
    {
        builder.ToTable("backups", "operations", table =>
            table.HasCheckConstraint(
                "backups_status_check",
                "status IN ('queued','running','completed','failed')"
            )
        );
        builder.HasKey(request => request.Id).HasName("backups_pkey");
        builder.Property(request => request.Id).HasColumnName("id").ValueGeneratedNever();
        builder
            .Property(request => request.RequestedUtc)
            .HasColumnName("requested_utc")
            .HasDefaultValueSql("now()");
        builder.Property(request => request.Status).HasColumnName("status").HasDefaultValue("queued");
        builder.Property(request => request.CompletedUtc).HasColumnName("completed_utc");
        builder.Property(request => request.SizeBytes).HasColumnName("size_bytes");
        builder.Property(request => request.Error).HasColumnName("error");
        builder
            .HasIndex(request => new { request.RequestedUtc, request.Id })
            .IsDescending(true, false)
            .HasDatabaseName("backup_page");

        // The application role can insert only the ID. Defaults and the backup worker own the other fields.
        foreach (
            var property in builder
                .Metadata.GetProperties()
                .Where(property => property.Name != nameof(BackupRequest.Id))
        )
        {
            property.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
        }
    }
}
