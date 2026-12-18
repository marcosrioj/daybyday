using Microsoft.EntityFrameworkCore;

namespace DayByDay.Tools.Migration.Runners;

// Keyless, read-only catalog mappings are used only by the offline migration tool.
internal sealed class SchemaCatalogDbContext(DbContextOptions<SchemaCatalogDbContext> options)
    : DbContext(options)
{
    private sealed record Column(string Schema, string Table);

    protected override void OnModelCreating(ModelBuilder builder)
    {
        var columns = builder.Entity<Column>().HasNoKey().ToView("columns", "information_schema");
        columns.Property(row => row.Schema).HasColumnName("table_schema");
        columns.Property(row => row.Table).HasColumnName("table_name");
    }

    public async Task<HashSet<string>> Inspect(string[] schemas, CancellationToken ct)
    {
        var tables = await Set<Column>()
            .Where(row => schemas.Contains(row.Schema))
            .Select(row => new { row.Schema, row.Table })
            .Distinct()
            .ToListAsync(ct);
        var installed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in tables.GroupBy(row => row.Schema))
        {
            var names = group.Select(row => row.Table).ToHashSet(StringComparer.Ordinal);
            if (!names.Contains("migrations") || !names.Contains("ef_migrations"))
            {
                throw new InvalidOperationException($"Incomplete migration metadata for {group.Key}.");
            }
            installed.Add(group.Key);
        }
        return installed;
    }
}
