using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace DayByDay.Tools.Migration.Runners;

internal enum Installation
{
    Empty,
    Legacy,
    Managed,
}

// Keyless, read-only catalog mappings are used only by the offline migration tool.
internal sealed class SchemaCatalogDbContext(DbContextOptions<SchemaCatalogDbContext> options)
    : DbContext(options)
{
    private sealed record Column(string Schema, string Table, string Name, string Type, string Nullable);

    private sealed record Constraint(string Schema, string Table, string Name, string Type);

    private sealed record Index(string Schema, string Table, string Name);

    protected override void OnModelCreating(ModelBuilder builder)
    {
        var columns = builder.Entity<Column>().HasNoKey().ToView("columns", "information_schema");
        columns.Property(row => row.Schema).HasColumnName("table_schema");
        columns.Property(row => row.Table).HasColumnName("table_name");
        columns.Property(row => row.Name).HasColumnName("column_name");
        columns.Property(row => row.Type).HasColumnName("data_type");
        columns.Property(row => row.Nullable).HasColumnName("is_nullable");

        var constraints = builder
            .Entity<Constraint>()
            .HasNoKey()
            .ToView("table_constraints", "information_schema");
        constraints.Property(row => row.Schema).HasColumnName("table_schema");
        constraints.Property(row => row.Table).HasColumnName("table_name");
        constraints.Property(row => row.Name).HasColumnName("constraint_name");
        constraints.Property(row => row.Type).HasColumnName("constraint_type");

        var indexes = builder.Entity<Index>().HasNoKey().ToView("pg_indexes", "pg_catalog");
        indexes.Property(row => row.Schema).HasColumnName("schemaname");
        indexes.Property(row => row.Table).HasColumnName("tablename");
        indexes.Property(row => row.Name).HasColumnName("indexname");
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
        if (versions != schemas.Length || (histories != 0 && histories != schemas.Length))
        {
            throw new InvalidOperationException(
                "Incomplete database. Check the installation before migrating."
            );
        }

        return histories == 0 ? Installation.Legacy : Installation.Managed;
    }

    public async Task ValidateLegacy(
        string schema,
        IReadOnlyList<MigrationOperation> operations,
        CancellationToken ct
    )
    {
        var columns = await Set<Column>().Where(row => row.Schema == schema).ToHashSetAsync(ct);
        var constraints = await Set<Constraint>().Where(row => row.Schema == schema).ToHashSetAsync(ct);
        var indexes = await Set<Index>().Where(row => row.Schema == schema).ToHashSetAsync(ct);
        foreach (var table in operations.OfType<CreateTableOperation>())
        {
            bool Has(string name, string type) => constraints.Contains(new(schema, table.Name, name, type));
            if (
                table.Columns.Any(column =>
                    !columns.Contains(
                        new(
                            schema,
                            table.Name,
                            column.Name,
                            column.ColumnType!,
                            column.IsNullable ? "YES" : "NO"
                        )
                    )
                )
                || !Has(table.PrimaryKey!.Name!, "PRIMARY KEY")
                || table.UniqueConstraints.Any(key => !Has(key.Name!, "UNIQUE"))
                || table.ForeignKeys.Any(key => !Has(key.Name!, "FOREIGN KEY"))
                || table.CheckConstraints.Any(check => !Has(check.Name!, "CHECK"))
            )
            {
                throw new InvalidOperationException(
                    $"Legacy table {schema}.{table.Name} does not match version 1."
                );
            }
        }
        foreach (var index in operations.OfType<CreateIndexOperation>())
        {
            if (!indexes.Contains(new(schema, index.Table, index.Name)))
            {
                throw new InvalidOperationException($"Legacy index {schema}.{index.Name} is missing.");
            }
        }
    }
}
