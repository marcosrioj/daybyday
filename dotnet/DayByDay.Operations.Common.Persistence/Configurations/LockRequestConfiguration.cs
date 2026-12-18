using DayByDay.Operations.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Operations.Common.Persistence.Configurations;

internal sealed class LockRequestConfiguration : IEntityTypeConfiguration<LockRequest>
{
    public void Configure(EntityTypeBuilder<LockRequest> builder)
    {
        builder.ToTable("locks", "operations");
        builder.HasKey(request => request.Id).HasName("locks_pkey");
        builder.Property(request => request.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
    }
}
