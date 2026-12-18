using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Operations.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218035527_InitialOperations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "operations");

        migrationBuilder.CreateTable(
            name: "backups",
            schema: "operations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                requested_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                status = table.Column<string>(type: "text", nullable: false, defaultValue: "queued"),
                completed_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                size_bytes = table.Column<long>(type: "bigint", nullable: true),
                error = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("backups_pkey", x => x.id);
                table.CheckConstraint("backups_status_check", "status IN ('queued','running','completed','failed')");
            });

        migrationBuilder.CreateTable(
            name: "locks",
            schema: "operations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()")
            },
            constraints: table =>
            {
                table.PrimaryKey("locks_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "migrations",
            schema: "operations",
            columns: table => new
            {
                version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("migrations_pkey", x => x.version);
            });

        migrationBuilder.InsertData(
            schema: "operations",
            table: "migrations",
            column: "version",
            value: 1);

        migrationBuilder.CreateIndex(
            name: "backup_page",
            schema: "operations",
            table: "backups",
            columns: new[] { "requested_utc", "id" },
            descending: new[] { true, false });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "backups",
            schema: "operations");

        migrationBuilder.DropTable(
            name: "locks",
            schema: "operations");

        migrationBuilder.DropTable(
            name: "migrations",
            schema: "operations");
    }
}
