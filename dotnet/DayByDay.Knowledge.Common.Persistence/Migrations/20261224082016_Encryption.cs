using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Knowledge.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261224082016_Encryption : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "answer_folded",
            schema: "knowledge",
            table: "questions");

        migrationBuilder.DropColumn(
            name: "question_folded",
            schema: "knowledge",
            table: "questions");

        migrationBuilder.AlterColumn<string>(
            name: "question",
            schema: "knowledge",
            table: "questions",
            type: "text",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(500)",
            oldMaxLength: 500);

        migrationBuilder.AlterColumn<string>(
            name: "answer",
            schema: "knowledge",
            table: "questions",
            type: "text",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(8000)",
            oldMaxLength: 8000,
            oldNullable: true);

        migrationBuilder.AddColumn<string>(
            name: "digest",
            schema: "knowledge",
            table: "questions",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "before_json",
            schema: "knowledge",
            table: "question_versions",
            type: "text",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "jsonb",
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "after_json",
            schema: "knowledge",
            table: "question_versions",
            type: "text",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "jsonb",
            oldNullable: true);

        migrationBuilder.CreateIndex(
            name: "questions_digest",
            schema: "knowledge",
            table: "questions",
            columns: new[] { "user_id", "digest" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "questions_digest",
            schema: "knowledge",
            table: "questions");

        migrationBuilder.DropColumn(
            name: "digest",
            schema: "knowledge",
            table: "questions");

        migrationBuilder.AlterColumn<string>(
            name: "question",
            schema: "knowledge",
            table: "questions",
            type: "character varying(500)",
            maxLength: 500,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "text");

        migrationBuilder.AlterColumn<string>(
            name: "answer",
            schema: "knowledge",
            table: "questions",
            type: "character varying(8000)",
            maxLength: 8000,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "text",
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "before_json",
            schema: "knowledge",
            table: "question_versions",
            type: "jsonb",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "text",
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "after_json",
            schema: "knowledge",
            table: "question_versions",
            type: "jsonb",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "text",
            oldNullable: true);

        migrationBuilder.AddColumn<string>(
            name: "answer_folded",
            schema: "knowledge",
            table: "questions",
            type: "text",
            nullable: true,
            computedColumnSql: "translate(answer, 'áàâãäåāăąçćčďéèêëēęěíìîïīłñńňóòôõöøōőřśšťúùûüūůűýÿźżžÁÀÂÃÄÅĀĂĄÇĆČĎÉÈÊËĒĘĚÍÌÎÏĪŁÑŃŇÓÒÔÕÖØŌŐŘŚŠŤÚÙÛÜŪŮŰÝŸŹŻŽ', 'aaaaaaaaacccdeeeeeeeiiiiilnnnoooooooorsstuuuuuuuyyzzzaaaaaaaaacccdeeeeeeeiiiiilnnnoooooooorsstuuuuuuuyyzzz')",
            stored: true);

        migrationBuilder.AddColumn<string>(
            name: "question_folded",
            schema: "knowledge",
            table: "questions",
            type: "text",
            nullable: true,
            computedColumnSql: "translate(question, 'áàâãäåāăąçćčďéèêëēęěíìîïīłñńňóòôõöøōőřśšťúùûüūůűýÿźżžÁÀÂÃÄÅĀĂĄÇĆČĎÉÈÊËĒĘĚÍÌÎÏĪŁÑŃŇÓÒÔÕÖØŌŐŘŚŠŤÚÙÛÜŪŮŰÝŸŹŻŽ', 'aaaaaaaaacccdeeeeeeeiiiiilnnnoooooooorsstuuuuuuuyyzzzaaaaaaaaacccdeeeeeeeiiiiilnnnoooooooorsstuuuuuuuyyzzz')",
            stored: true);
    }
}
