using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Security.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218040105_ReplaceLegacyGrant : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "muse",
            schema: "security");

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
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "mcp_grants",
            schema: "security");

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
    }
}
