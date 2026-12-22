using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Planning.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261222014017_AttachmentStorage : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<byte[]>(
            name: "content",
            schema: "planning",
            table: "attachments",
            type: "bytea",
            nullable: true,
            oldClrType: typeof(byte[]),
            oldType: "bytea");

        migrationBuilder.AddColumn<string>(
            name: "storage_key",
            schema: "planning",
            table: "attachments",
            type: "character varying(300)",
            maxLength: 300,
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "attachments_bytes_in_one_place",
            schema: "planning",
            table: "attachments",
            sql: "(content IS NULL) <> (storage_key IS NULL)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "attachments_bytes_in_one_place",
            schema: "planning",
            table: "attachments");

        migrationBuilder.DropColumn(
            name: "storage_key",
            schema: "planning",
            table: "attachments");

        migrationBuilder.AlterColumn<byte[]>(
            name: "content",
            schema: "planning",
            table: "attachments",
            type: "bytea",
            nullable: false,
            defaultValue: new byte[0],
            oldClrType: typeof(byte[]),
            oldType: "bytea",
            oldNullable: true);
    }
}
