using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Knowledge.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218180210_RemoveQuestionTagArrays : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "questions_tags",
            schema: "knowledge",
            table: "questions");

        migrationBuilder.DropColumn(
            name: "tags",
            schema: "knowledge",
            table: "questions");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string[]>(
            name: "tags",
            schema: "knowledge",
            table: "questions",
            type: "text[]",
            nullable: false,
            defaultValue: new string[0]);

        migrationBuilder.CreateIndex(
            name: "questions_tags",
            schema: "knowledge",
            table: "questions",
            column: "tags")
            .Annotation("Npgsql:IndexMethod", "gin");
    }
}
