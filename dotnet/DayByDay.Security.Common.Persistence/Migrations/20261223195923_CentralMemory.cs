using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Security.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261223195923_CentralMemory : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "central_memory",
            schema: "security",
            table: "oauth_grants",
            type: "boolean",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "central_memory_asked_utc",
            schema: "security",
            table: "oauth_grants",
            type: "timestamp with time zone",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "central_memory",
            schema: "security",
            table: "oauth_grants");

        migrationBuilder.DropColumn(
            name: "central_memory_asked_utc",
            schema: "security",
            table: "oauth_grants");
    }
}
