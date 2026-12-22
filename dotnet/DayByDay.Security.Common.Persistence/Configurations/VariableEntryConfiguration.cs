using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class VariableEntryConfiguration : IEntityTypeConfiguration<VariableEntry>
{
    public void Configure(EntityTypeBuilder<VariableEntry> builder)
    {
        builder.ToTable("variables", "security");
        builder.HasKey(row => row.Name).HasName("variables_pkey");
        builder.Property(row => row.Name).HasColumnName("name").HasMaxLength(64).ValueGeneratedNever();
        builder.Property(row => row.Value).HasColumnName("value").HasMaxLength(400);
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder.Property(row => row.UpdatedBy).HasColumnName("updated_by");
    }
}
