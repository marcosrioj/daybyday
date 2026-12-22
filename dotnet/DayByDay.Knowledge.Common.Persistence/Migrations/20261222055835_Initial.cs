using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Knowledge.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261222055835_Initial : Migration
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
            name: "question_versions",
            schema: "knowledge",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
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

        migrationBuilder.CreateTable(
            name: "questions",
            schema: "knowledge",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                question = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                answer = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                version = table.Column<int>(type: "integer", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                source = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                answer_folded = table.Column<string>(type: "text", nullable: true, computedColumnSql: "translate(answer, 'áàâãäåāăąçćčďéèêëēęěíìîïīłñńňóòôõöøōőřśšťúùûüūůűýÿźżžÁÀÂÃÄÅĀĂĄÇĆČĎÉÈÊËĒĘĚÍÌÎÏĪŁÑŃŇÓÒÔÕÖØŌŐŘŚŠŤÚÙÛÜŪŮŰÝŸŹŻŽ', 'aaaaaaaaacccdeeeeeeeiiiiilnnnoooooooorsstuuuuuuuyyzzzaaaaaaaaacccdeeeeeeeiiiiilnnnoooooooorsstuuuuuuuyyzzz')", stored: true),
                question_folded = table.Column<string>(type: "text", nullable: true, computedColumnSql: "translate(question, 'áàâãäåāăąçćčďéèêëēęěíìîïīłñńňóòôõöøōőřśšťúùûüūůűýÿźżžÁÀÂÃÄÅĀĂĄÇĆČĎÉÈÊËĒĘĚÍÌÎÏĪŁÑŃŇÓÒÔÕÖØŌŐŘŚŠŤÚÙÛÜŪŮŰÝŸŹŻŽ', 'aaaaaaaaacccdeeeeeeeiiiiilnnnoooooooorsstuuuuuuuyyzzzaaaaaaaaacccdeeeeeeeiiiiilnnnoooooooorsstuuuuuuuyyzzz')", stored: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("questions_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "tags",
            schema: "knowledge",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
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

        migrationBuilder.InsertData(
            schema: "knowledge",
            table: "migrations",
            column: "version",
            value: 2);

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
            name: "question_versions_created",
            schema: "knowledge",
            table: "question_versions",
            columns: new[] { "user_id", "created_utc" });

        migrationBuilder.CreateIndex(
            name: "question_versions_operation_id",
            schema: "knowledge",
            table: "question_versions",
            column: "operation_id");

        migrationBuilder.CreateIndex(
            name: "question_versions_question",
            schema: "knowledge",
            table: "question_versions",
            columns: new[] { "user_id", "question_id", "created_utc" });

        migrationBuilder.CreateIndex(
            name: "questions_updated",
            schema: "knowledge",
            table: "questions",
            columns: new[] { "user_id", "updated_utc", "id" });

        migrationBuilder.CreateIndex(
            name: "tags_name",
            schema: "knowledge",
            table: "tags",
            columns: new[] { "user_id", "name" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "migrations",
            schema: "knowledge");

        migrationBuilder.DropTable(
            name: "question_tags",
            schema: "knowledge");

        migrationBuilder.DropTable(
            name: "question_versions",
            schema: "knowledge");

        migrationBuilder.DropTable(
            name: "questions",
            schema: "knowledge");

        migrationBuilder.DropTable(
            name: "tags",
            schema: "knowledge");
    }
}
