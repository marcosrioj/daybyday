using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Security.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261221222749_GoogleGrants : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "google_grants",
            schema: "security",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                payload = table.Column<byte[]>(type: "bytea", maxLength: 16384, nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("google_grants_pkey", x => x.user_id);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "google_grants",
            schema: "security");
    }
}
