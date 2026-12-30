using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Messages.Common.Persistence.Configurations;

internal sealed class InstallationEntryConfiguration : IEntityTypeConfiguration<InstallationEntry>
{
    public void Configure(EntityTypeBuilder<InstallationEntry> builder)
    {
        builder.ToTable("installation", "messages", table =>
        {
            table.HasCheckConstraint("installation_single", "id = 1");
        });
        builder.HasKey(row => row.Id).HasName("installation_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.Identity).HasColumnName("identity").HasMaxLength(64);
        builder.Property(row => row.HeldUtc).HasColumnName("held_utc");
        builder.Property(row => row.InboundCheckedUtc).HasColumnName("inbound_checked_utc");
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
    }
}
