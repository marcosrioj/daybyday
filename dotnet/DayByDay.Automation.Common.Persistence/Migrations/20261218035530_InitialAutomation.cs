using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Automation.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218035530_InitialAutomation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "automation");

        migrationBuilder.CreateTable(
            name: "migrations",
            schema: "automation",
            columns: table => new
            {
                version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("migrations_pkey", x => x.version);
            });

        migrationBuilder.CreateTable(
            name: "routines",
            schema: "automation",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                definition = table.Column<byte[]>(type: "bytea", nullable: false),
                snapshot = table.Column<byte[]>(type: "bytea", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("routines_pkey", x => x.id);
                table.CheckConstraint("routines_version_check", "version > 0");
            });

        migrationBuilder.CreateTable(
            name: "runs",
            schema: "automation",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                routine_id = table.Column<Guid>(type: "uuid", nullable: false),
                scheduled_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                finished_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                status = table.Column<string>(type: "text", nullable: false),
                ticket = table.Column<byte[]>(type: "bytea", nullable: false),
                result = table.Column<byte[]>(type: "bytea", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("runs_pkey", x => x.id);
                table.UniqueConstraint("runs_routine_id_scheduled_utc_key", x => new { x.routine_id, x.scheduled_utc });
                table.ForeignKey(
                    name: "runs_routine_id_fkey",
                    column: x => x.routine_id,
                    principalSchema: "automation",
                    principalTable: "routines",
                    principalColumn: "id");
            });

        migrationBuilder.InsertData(
            schema: "automation",
            table: "migrations",
            column: "version",
            value: 1);

        migrationBuilder.CreateIndex(
            name: "pending_runs",
            schema: "automation",
            table: "runs",
            columns: new[] { "status", "scheduled_utc" });

        migrationBuilder.CreateIndex(
            name: "run_page",
            schema: "automation",
            table: "runs",
            columns: new[] { "scheduled_utc", "id" },
            descending: new[] { true, false });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "migrations",
            schema: "automation");

        migrationBuilder.DropTable(
            name: "runs",
            schema: "automation");

        migrationBuilder.DropTable(
            name: "routines",
            schema: "automation");
    }
}
