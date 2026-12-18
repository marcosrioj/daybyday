using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Automation.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218171322_PlainSchedules : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DeleteData(
            schema: "automation",
            table: "migrations",
            keyColumn: "version",
            keyValue: 1);

        migrationBuilder.DropColumn(
            name: "snapshot",
            schema: "automation",
            table: "routines");

        migrationBuilder.RenameColumn(
            name: "ticket",
            schema: "automation",
            table: "runs",
            newName: "request");

        migrationBuilder.RenameColumn(
            name: "result",
            schema: "automation",
            table: "runs",
            newName: "summary");

        migrationBuilder.RenameColumn(
            name: "definition",
            schema: "automation",
            table: "routines",
            newName: "schedule");

        migrationBuilder.AlterColumn<string>(
            name: "request",
            schema: "automation",
            table: "runs",
            type: "text",
            nullable: false,
            oldClrType: typeof(byte[]),
            oldType: "bytea");

        migrationBuilder.AlterColumn<string>(
            name: "summary",
            schema: "automation",
            table: "runs",
            type: "text",
            nullable: true,
            oldClrType: typeof(byte[]),
            oldType: "bytea",
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "schedule",
            schema: "automation",
            table: "routines",
            type: "text",
            nullable: false,
            oldClrType: typeof(byte[]),
            oldType: "bytea");

        migrationBuilder.InsertData(
            schema: "automation",
            table: "migrations",
            column: "version",
            value: 2);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DeleteData(
            schema: "automation",
            table: "migrations",
            keyColumn: "version",
            keyValue: 2);

        migrationBuilder.RenameColumn(
            name: "summary",
            schema: "automation",
            table: "runs",
            newName: "result");

        migrationBuilder.RenameColumn(
            name: "request",
            schema: "automation",
            table: "runs",
            newName: "ticket");

        migrationBuilder.RenameColumn(
            name: "schedule",
            schema: "automation",
            table: "routines",
            newName: "definition");

        migrationBuilder.AlterColumn<byte[]>(
            name: "result",
            schema: "automation",
            table: "runs",
            type: "bytea",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "text",
            oldNullable: true);

        migrationBuilder.AlterColumn<byte[]>(
            name: "ticket",
            schema: "automation",
            table: "runs",
            type: "bytea",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "text");

        migrationBuilder.AlterColumn<byte[]>(
            name: "definition",
            schema: "automation",
            table: "routines",
            type: "bytea",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "text");

        migrationBuilder.AddColumn<byte[]>(
            name: "snapshot",
            schema: "automation",
            table: "routines",
            type: "bytea",
            nullable: false,
            defaultValue: new byte[0]);

        migrationBuilder.InsertData(
            schema: "automation",
            table: "migrations",
            column: "version",
            value: 1);
    }
}
