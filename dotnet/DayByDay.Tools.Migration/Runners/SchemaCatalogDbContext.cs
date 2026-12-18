using Microsoft.EntityFrameworkCore;

namespace DayByDay.Tools.Migration.Runners;

internal enum Installation
{
    Empty,
    Managed,
}

// Keyless, read-only catalog mappings are used only by the offline migration tool.
internal sealed class SchemaCatalogDbContext(DbContextOptions<SchemaCatalogDbContext> options)
    : DbContext(options)
{
    private sealed record Column(string Schema, string Table, string Name, string Type, string Nullable);

    protected override void OnModelCreating(ModelBuilder builder)
    {
        var columns = builder.Entity<Column>().HasNoKey().ToView("columns", "information_schema");
        columns.Property(row => row.Schema).HasColumnName("table_schema");
        columns.Property(row => row.Table).HasColumnName("table_name");
        columns.Property(row => row.Name).HasColumnName("column_name");
        columns.Property(row => row.Type).HasColumnName("data_type");
        columns.Property(row => row.Nullable).HasColumnName("is_nullable");
    }

    public async Task<Installation> Inspect(string[] schemas, CancellationToken ct)
    {
        var tables = await Set<Column>()
            .Where(row => schemas.Contains(row.Schema))
            .Select(row => new { row.Schema, row.Table })
            .Distinct()
            .ToListAsync(ct);
        if (tables.Count == 0)
        {
            return Installation.Empty;
        }

        var versions = tables.Count(row => row.Table == "migrations");
        var histories = tables.Count(row => row.Table == "ef_migrations");
        if (versions != schemas.Length || histories != schemas.Length)
        {
            throw new InvalidOperationException(
                "Incomplete database. Check the installation before migrating."
            );
        }

        return Installation.Managed;
    }
}
