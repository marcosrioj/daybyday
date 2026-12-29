using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Sms.Common.Persistence.Configurations;

internal sealed class LineEntryConfiguration : IEntityTypeConfiguration<LineEntry>
{
    public void Configure(EntityTypeBuilder<LineEntry> builder)
    {
        builder.ToTable("lines", "sms", table =>
        {
            table.HasCheckConstraint("lines_provider", "provider IN ('twilio', 'simulated')");
            table.HasCheckConstraint("lines_status", "status IN ('active', 'suspended', 'retired')");
            table.HasCheckConstraint(
                "lines_registration",
                "registration IN ('unverified', 'pending', 'approved', 'not_required', 'rejected')"
            );
            table.HasCheckConstraint("lines_generation", "generation >= 1");
        });
        builder.HasKey(row => row.Id).HasName("lines_pkey");
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.Provider).HasColumnName("provider").HasMaxLength(16);
        builder.Property(row => row.Label).HasColumnName("label").HasMaxLength(60);
        builder.Property(row => row.Phone).HasColumnName("phone").HasMaxLength(16);
        builder.Property(row => row.PhoneSid).HasColumnName("phone_sid").HasMaxLength(34);
        builder.Property(row => row.ServiceSid).HasColumnName("service_sid").HasMaxLength(34);
        builder.Property(row => row.Country).HasColumnName("country").HasMaxLength(2);
        builder.Property(row => row.Status).HasColumnName("status").HasMaxLength(16);
        builder.Property(row => row.Generation).HasColumnName("generation");
        builder.Property(row => row.QuarantineUntilUtc).HasColumnName("quarantine_until_utc");
        builder.Property(row => row.Registration).HasColumnName("registration").HasMaxLength(16);
        builder
            .Property(row => row.RegistrationReference)
            .HasColumnName("registration_reference")
            .HasMaxLength(120);
        builder.Property(row => row.RegistrationCheckedUtc).HasColumnName("registration_checked_utc");
        builder.Property(row => row.OptOutReady).HasColumnName("opt_out_ready");
        builder.Property(row => row.OptOutCheckedUtc).HasColumnName("opt_out_checked_utc");
        builder.Property(row => row.LastInboundUtc).HasColumnName("last_inbound_utc");
        builder.Property(row => row.LastStatusUtc).HasColumnName("last_status_utc");
        builder.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.Property(row => row.UpdatedUtc).HasColumnName("updated_utc");
        builder.HasIndex(row => row.Phone).IsUnique().HasDatabaseName("lines_phone");
        builder.HasIndex(row => row.PhoneSid).IsUnique().HasDatabaseName("lines_phone_sid");
    }
}
