using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Planning.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261222183610_Agent : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "agent",
            schema: "planning",
            table: "record_versions",
            type: "character varying(80)",
            maxLength: 80,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "agent",
            schema: "planning",
            table: "record_versions");
    }
}
