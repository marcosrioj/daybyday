using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Security.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261222014921_Variables : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "variables",
            schema: "security",
            columns: table => new
            {
                name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                value = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("variables_pkey", x => x.name);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "variables",
            schema: "security");
    }
}
