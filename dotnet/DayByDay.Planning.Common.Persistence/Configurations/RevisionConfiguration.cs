using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Planning.Common.Persistence.Configurations;

internal sealed class RevisionConfiguration : IEntityTypeConfiguration<Revision>
{
    public void Configure(EntityTypeBuilder<Revision> builder)
    {
        builder.ToTable("history", "planning");
        builder.HasKey(revision => new { revision.Id, revision.Version }).HasName("history_pkey");
        builder.Property(revision => revision.Id).HasColumnName("id");
        builder.Property(revision => revision.Version).HasColumnName("version");
        builder.Property(revision => revision.Payload).HasColumnName("payload");
        builder
            .HasOne<Item>()
            .WithMany()
            .HasForeignKey(revision => revision.Id)
            .HasConstraintName("history_id_fkey")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
