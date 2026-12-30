using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Messages.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229194901_FreeMessages : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "sorting",
            schema: "sms",
            table: "phones",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "blocked_utc",
            schema: "sms",
            table: "participants",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "effect",
            schema: "sms",
            table: "messages",
            type: "character varying(16)",
            maxLength: 16,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "item_id",
            schema: "sms",
            table: "messages",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "item_kind",
            schema: "sms",
            table: "messages",
            type: "character varying(8)",
            maxLength: 8,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "proposal",
            schema: "sms",
            table: "messages",
            type: "text",
            nullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "item_kind",
            schema: "sms",
            table: "conversations",
            type: "character varying(8)",
            maxLength: 8,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(8)",
            oldMaxLength: 8);

        migrationBuilder.AlterColumn<string>(
            name: "item_id",
            schema: "sms",
            table: "conversations",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(64)",
            oldMaxLength: 64);

        migrationBuilder.AddCheckConstraint(
            name: "messages_effect",
            schema: "sms",
            table: "messages",
            sql: "effect IN ('created', 'linked', 'suggested', 'applied', 'dismissed')");

        migrationBuilder.AddCheckConstraint(
            name: "messages_item",
            schema: "sms",
            table: "messages",
            sql: "(effect IS NULL) = (item_id IS NULL) AND (item_kind IS NULL) = (item_id IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "messages_item_kind",
            schema: "sms",
            table: "messages",
            sql: "item_kind IN ('task', 'event')");

        migrationBuilder.AddCheckConstraint(
            name: "conversations_item",
            schema: "sms",
            table: "conversations",
            sql: "(item_kind IS NULL) = (item_id IS NULL)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "messages_effect",
            schema: "sms",
            table: "messages");

        migrationBuilder.DropCheckConstraint(
            name: "messages_item",
            schema: "sms",
            table: "messages");

        migrationBuilder.DropCheckConstraint(
            name: "messages_item_kind",
            schema: "sms",
            table: "messages");

        migrationBuilder.DropCheckConstraint(
            name: "conversations_item",
            schema: "sms",
            table: "conversations");

        migrationBuilder.DropColumn(
            name: "sorting",
            schema: "sms",
            table: "phones");

        migrationBuilder.DropColumn(
            name: "blocked_utc",
            schema: "sms",
            table: "participants");

        migrationBuilder.DropColumn(
            name: "effect",
            schema: "sms",
            table: "messages");

        migrationBuilder.DropColumn(
            name: "item_id",
            schema: "sms",
            table: "messages");

        migrationBuilder.DropColumn(
            name: "item_kind",
            schema: "sms",
            table: "messages");

        migrationBuilder.DropColumn(
            name: "proposal",
            schema: "sms",
            table: "messages");

        migrationBuilder.AlterColumn<string>(
            name: "item_kind",
            schema: "sms",
            table: "conversations",
            type: "character varying(8)",
            maxLength: 8,
            nullable: false,
            defaultValue: "",
            oldClrType: typeof(string),
            oldType: "character varying(8)",
            oldMaxLength: 8,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "item_id",
            schema: "sms",
            table: "conversations",
            type: "character varying(64)",
            maxLength: 64,
            nullable: false,
            defaultValue: "",
            oldClrType: typeof(string),
            oldType: "character varying(64)",
            oldMaxLength: 64,
            oldNullable: true);
    }
}
