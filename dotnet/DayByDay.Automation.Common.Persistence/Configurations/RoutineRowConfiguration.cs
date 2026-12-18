using DayByDay.Automation.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Automation.Common.Persistence.Configurations;

internal sealed class RoutineRowConfiguration : IEntityTypeConfiguration<RoutineRow>
{
    public void Configure(EntityTypeBuilder<RoutineRow> builder)
    {
        builder.ToTable("routines", "automation", table =>
            table.HasCheckConstraint("routines_version_check", "version > 0")
        );
        builder.HasKey(row => row.Id).HasName("routines_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
        builder.Property(row => row.Definition).HasColumnName("definition");
        builder.Property(row => row.Snapshot).HasColumnName("snapshot");
    }
}
