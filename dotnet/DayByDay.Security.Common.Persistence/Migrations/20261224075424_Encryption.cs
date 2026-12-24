using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Security.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261224075424_Encryption : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<byte[]>(
            name: "encryption_key",
            schema: "security",
            table: "users",
            type: "bytea",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "key_changed_utc",
            schema: "security",
            table: "users",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "detail",
            schema: "security",
            table: "activity",
            type: "text",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(2000)",
            oldMaxLength: 2000);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "encryption_key",
            schema: "security",
            table: "users");

        migrationBuilder.DropColumn(
            name: "key_changed_utc",
            schema: "security",
            table: "users");

        migrationBuilder.AlterColumn<string>(
            name: "detail",
            schema: "security",
            table: "activity",
            type: "character varying(2000)",
            maxLength: 2000,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "text");
    }
}
