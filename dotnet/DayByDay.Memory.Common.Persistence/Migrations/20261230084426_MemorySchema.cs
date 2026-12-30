using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Memory.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261230084426_MemorySchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "memory");

        migrationBuilder.RenameTable(
            name: "tags",
            schema: "knowledge",
            newName: "tags",
            newSchema: "memory");

        migrationBuilder.RenameTable(
            name: "questions",
            schema: "knowledge",
            newName: "questions",
            newSchema: "memory");

        migrationBuilder.RenameTable(
            name: "question_versions",
            schema: "knowledge",
            newName: "question_versions",
            newSchema: "memory");

        migrationBuilder.RenameTable(
            name: "question_tags",
            schema: "knowledge",
            newName: "question_tags",
            newSchema: "memory");

        migrationBuilder.RenameTable(
            name: "migrations",
            schema: "knowledge",
            newName: "migrations",
            newSchema: "memory");

        // Nothing is left in it. PostgreSQL refuses to drop a schema that still holds something.
        migrationBuilder.DropSchema(
            name: "knowledge");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "knowledge");

        migrationBuilder.RenameTable(
            name: "tags",
            schema: "memory",
            newName: "tags",
            newSchema: "knowledge");

        migrationBuilder.RenameTable(
            name: "questions",
            schema: "memory",
            newName: "questions",
            newSchema: "knowledge");

        migrationBuilder.RenameTable(
            name: "question_versions",
            schema: "memory",
            newName: "question_versions",
            newSchema: "knowledge");

        migrationBuilder.RenameTable(
            name: "question_tags",
            schema: "memory",
            newName: "question_tags",
            newSchema: "knowledge");

        migrationBuilder.RenameTable(
            name: "migrations",
            schema: "memory",
            newName: "migrations",
            newSchema: "knowledge");
    }
}
