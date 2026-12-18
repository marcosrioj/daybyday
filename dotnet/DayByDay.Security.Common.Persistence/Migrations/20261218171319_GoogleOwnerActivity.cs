using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Security.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218171319_GoogleOwnerActivity : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "audit",
            schema: "security");

        migrationBuilder.DropTable(
            name: "mcp_grants",
            schema: "security");

        migrationBuilder.DropTable(
            name: "owner",
            schema: "security");

        migrationBuilder.DeleteData(
            schema: "security",
            table: "migrations",
            keyColumn: "version",
            keyValue: 1);

        migrationBuilder.CreateTable(
            name: "activity",
            schema: "security",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                interaction_id = table.Column<Guid>(type: "uuid", nullable: true),
                source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                action = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                target = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                detail = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                outcome = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                started_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                finished_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("activity_pkey", x => x.id);
                table.ForeignKey(
                    name: "activity_interaction_fk",
                    column: x => x.interaction_id,
                    principalSchema: "security",
                    principalTable: "activity",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.InsertData(
            schema: "security",
            table: "migrations",
            column: "version",
            value: 2);

        migrationBuilder.CreateIndex(
            name: "activity_interaction",
            schema: "security",
            table: "activity",
            column: "interaction_id");

        migrationBuilder.CreateIndex(
            name: "activity_time",
            schema: "security",
            table: "activity",
            columns: new[] { "started_utc", "id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "activity",
            schema: "security");

        migrationBuilder.DeleteData(
            schema: "security",
            table: "migrations",
            keyColumn: "version",
            keyValue: 2);

        migrationBuilder.CreateTable(
            name: "audit",
            schema: "security",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                correlation = table.Column<Guid>(type: "uuid", nullable: false),
                occurred_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, defaultValueSql: "now()"),
                outcome = table.Column<string>(type: "text", nullable: false),
                scope = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("audit_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "mcp_grants",
            schema: "security",
            columns: table => new
            {
                singleton = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                grant_data = table.Column<byte[]>(type: "bytea", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("mcp_grants_pkey", x => x.singleton);
                table.CheckConstraint("mcp_grants_singleton_check", "singleton");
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
}
