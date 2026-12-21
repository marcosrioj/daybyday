using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Security.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261221213433_Users : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "users",
            schema: "security",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                google_subject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                role = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_seen_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                disabled_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("users_pkey", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "users_email",
            schema: "security",
            table: "users",
            column: "email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "users_subject",
            schema: "security",
            table: "users",
            column: "google_subject",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "users",
            schema: "security");
    }
}
