using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Knowledge.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218174852_InitialQuestions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "knowledge");

        migrationBuilder.CreateTable(
            name: "migrations",
            schema: "knowledge",
            columns: table => new
            {
                version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("migrations_pkey", x => x.version);
            });

        migrationBuilder.CreateTable(
            name: "questions",
            schema: "knowledge",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                question = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                answer = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                tags = table.Column<string[]>(type: "text[]", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                source = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("questions_pkey", x => x.id);
            });

        migrationBuilder.InsertData(
            schema: "knowledge",
            table: "migrations",
            column: "version",
            value: 2);

        migrationBuilder.CreateIndex(
            name: "questions_tags",
            schema: "knowledge",
            table: "questions",
            column: "tags")
            .Annotation("Npgsql:IndexMethod", "gin");

        migrationBuilder.CreateIndex(
            name: "questions_updated",
            schema: "knowledge",
            table: "questions",
            columns: new[] { "updated_utc", "id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "migrations",
            schema: "knowledge");

        migrationBuilder.DropTable(
            name: "questions",
            schema: "knowledge");
    }
}
