using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Security.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218035524_InitialSecurity : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "security");

        migrationBuilder.CreateTable(
            name: "audit",
            schema: "security",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                occurred_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, defaultValueSql: "now()"),
                scope = table.Column<string>(type: "text", nullable: false),
                outcome = table.Column<string>(type: "text", nullable: false),
                correlation = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("audit_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "migrations",
            schema: "security",
            columns: table => new
            {
                version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("migrations_pkey", x => x.version);
            });

        migrationBuilder.CreateTable(
            name: "muse",
            schema: "security",
            columns: table => new
            {
                singleton = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                grant_data = table.Column<byte[]>(type: "bytea", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("muse_pkey", x => x.singleton);
                table.CheckConstraint("muse_singleton_check", "singleton");
            });

        migrationBuilder.CreateTable(
            name: "owner",
            schema: "security",
            columns: table => new
            {
                singleton = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                envelope = table.Column<byte[]>(type: "bytea", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("owner_pkey", x => x.singleton);
                table.CheckConstraint("owner_singleton_check", "singleton");
            });

        migrationBuilder.InsertData(
            schema: "security",
            table: "migrations",
            column: "version",
            value: 1);

        migrationBuilder.CreateIndex(
            name: "audit_time",
            schema: "security",
            table: "audit",
            column: "occurred_utc");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "audit",
            schema: "security");

        migrationBuilder.DropTable(
            name: "migrations",
            schema: "security");

        migrationBuilder.DropTable(
            name: "muse",
            schema: "security");

        migrationBuilder.DropTable(
            name: "owner",
            schema: "security");
    }
}
