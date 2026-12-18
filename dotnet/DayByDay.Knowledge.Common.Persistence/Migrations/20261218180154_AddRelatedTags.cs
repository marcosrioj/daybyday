using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Knowledge.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218180154_AddRelatedTags : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "tags",
            schema: "knowledge",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("tags_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "question_tags",
            schema: "knowledge",
            columns: table => new
            {
                question_id = table.Column<Guid>(type: "uuid", nullable: false),
                tag_id = table.Column<Guid>(type: "uuid", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("question_tags_pkey", x => new { x.question_id, x.tag_id });
                table.ForeignKey(
                    name: "question_tags_question_fk",
                    column: x => x.question_id,
                    principalSchema: "knowledge",
                    principalTable: "questions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "question_tags_tag_fk",
                    column: x => x.tag_id,
                    principalSchema: "knowledge",
                    principalTable: "tags",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "question_tags_order",
            schema: "knowledge",
            table: "question_tags",
            columns: new[] { "question_id", "position" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "question_tags_tag",
            schema: "knowledge",
            table: "question_tags",
            column: "tag_id");

        migrationBuilder.CreateIndex(
            name: "tags_name",
            schema: "knowledge",
            table: "tags",
            column: "name",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "question_tags",
            schema: "knowledge");

        migrationBuilder.DropTable(
            name: "tags",
            schema: "knowledge");
    }
}
