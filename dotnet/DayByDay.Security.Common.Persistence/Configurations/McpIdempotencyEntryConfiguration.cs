using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DayByDay.Security.Common.Persistence.Configurations;

internal sealed class McpIdempotencyEntryConfiguration : IEntityTypeConfiguration<McpIdempotencyEntry>
{
    public void Configure(EntityTypeBuilder<McpIdempotencyEntry> builder)
    {
        builder.ToTable("mcp_idempotency", "security", table =>
            table.HasCheckConstraint("mcp_idempotency_size", "char_length(result) <= 1048576")
        );
        builder.HasKey(row => new { row.UserId, row.Key }).HasName("mcp_idempotency_pkey");
        builder.Property(row => row.UserId).HasColumnName("user_id").ValueGeneratedNever();
        builder.Property(row => row.Key).HasColumnName("key").HasMaxLength(128);
        builder.Property(row => row.Action).HasColumnName("action").HasMaxLength(128);
        builder.Property(row => row.Hash).HasColumnName("hash").HasMaxLength(128);
        builder.Property(row => row.Result).HasColumnName("result").HasColumnType("text");
        builder.Property(row => row.CreatedUtc).HasColumnName("created_utc");
        builder.HasIndex(row => row.CreatedUtc).HasDatabaseName("mcp_idempotency_created_idx");
    }
}
