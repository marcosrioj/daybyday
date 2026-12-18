using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Planning.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218035520_InitialPlanning : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "planning");

        migrationBuilder.CreateTable(
            name: "items",
            schema: "planning",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                payload = table.Column<byte[]>(type: "bytea", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("items_pkey", x => x.id);
                table.CheckConstraint("items_version_check", "version > 0");
            });

        migrationBuilder.CreateTable(
            name: "migrations",
            schema: "planning",
            columns: table => new
            {
                version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("migrations_pkey", x => x.version);
            });

        migrationBuilder.CreateTable(
            name: "history",
            schema: "planning",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                payload = table.Column<byte[]>(type: "bytea", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("history_pkey", x => new { x.id, x.version });
                table.ForeignKey(
                    name: "history_id_fkey",
                    column: x => x.id,
                    principalSchema: "planning",
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "outbox",
            schema: "planning",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                item_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, defaultValueSql: "now()")
            },
            constraints: table =>
            {
                table.PrimaryKey("outbox_pkey", x => x.id);
                table.ForeignKey(
                    name: "outbox_item_id_fkey",
                    column: x => x.item_id,
                    principalSchema: "planning",
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            schema: "planning",
            table: "migrations",
            column: "version",
            value: 1);

        migrationBuilder.CreateIndex(
            name: "item_page",
            schema: "planning",
            table: "items",
            columns: new[] { "created_utc", "id" },
            descending: new[] { true, false });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "history",
            schema: "planning");

        migrationBuilder.DropTable(
            name: "migrations",
            schema: "planning");

        migrationBuilder.DropTable(
            name: "outbox",
            schema: "planning");

        migrationBuilder.DropTable(
            name: "items",
            schema: "planning");
    }
}
