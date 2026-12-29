using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Sms.Common.Persistence.Configurations;

internal sealed class ContactEntryConfiguration : IEntityTypeConfiguration<ContactEntry>
{
    public void Configure(EntityTypeBuilder<ContactEntry> builder)
    {
        builder.ToTable("contacts", "sms");
        builder
            .HasKey(row => new
            {
                row.LineId,
                row.Generation,
                row.Recipient,
            })
            .HasName("contacts_pkey");
        builder.Property(row => row.LineId).HasColumnName("line_id");
        builder.Property(row => row.Generation).HasColumnName("generation");
        builder.Property(row => row.Recipient).HasColumnName("recipient").HasMaxLength(64);
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.LastUtc).HasColumnName("last_utc");
        builder.HasIndex(row => new { row.LineId, row.Recipient }).HasDatabaseName("contacts_recipient");
    }
}
