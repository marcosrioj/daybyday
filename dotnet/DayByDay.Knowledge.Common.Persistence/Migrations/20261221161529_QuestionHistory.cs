using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Knowledge.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261221161529_QuestionHistory : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "question_versions",
            schema: "knowledge",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                question_id = table.Column<Guid>(type: "uuid", nullable: false),
                record_version = table.Column<int>(type: "integer", nullable: false),
                operation = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                source = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                before_json = table.Column<string>(type: "jsonb", nullable: true),
                after_json = table.Column<string>(type: "jsonb", nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                undone_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("question_versions_pkey", x => x.id);
                table.CheckConstraint("question_versions_operation", "operation IN ('create', 'update', 'delete')");
            });

        migrationBuilder.CreateIndex(
            name: "question_versions_created",
            schema: "knowledge",
            table: "question_versions",
            column: "created_utc");

        migrationBuilder.CreateIndex(
            name: "question_versions_operation_id",
            schema: "knowledge",
            table: "question_versions",
            column: "operation_id");

        migrationBuilder.CreateIndex(
            name: "question_versions_question",
            schema: "knowledge",
            table: "question_versions",
            columns: new[] { "question_id", "created_utc" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "question_versions",
            schema: "knowledge");
    }
}
