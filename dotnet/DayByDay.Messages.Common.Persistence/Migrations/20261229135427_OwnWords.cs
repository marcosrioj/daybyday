using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Messages.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229135427_OwnWords : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "codes",
            schema: "sms");

        migrationBuilder.DropCheckConstraint(
            name: "verifications_state",
            schema: "sms",
            table: "verifications");

        migrationBuilder.DropCheckConstraint(
            name: "consents_purpose",
            schema: "sms",
            table: "consents");

        migrationBuilder.DropColumn(
            name: "country",
            schema: "sms",
            table: "lines");

        migrationBuilder.DropColumn(
            name: "item_version",
            schema: "sms",
            table: "conversations");

        migrationBuilder.DropColumn(
            name: "last_utc",
            schema: "sms",
            table: "contacts");

        migrationBuilder.AddColumn<bool>(
            name: "reading",
            schema: "sms",
            table: "phones",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddCheckConstraint(
            name: "verifications_state",
            schema: "sms",
            table: "verifications",
            sql: "state IN ('pending', 'approved', 'failed', 'replaced')");

        migrationBuilder.AddCheckConstraint(
            name: "consents_purpose",
            schema: "sms",
            table: "consents",
            sql: "purpose IN ('verification', 'reminders', 'commands', 'forwarding', 'previews', 'responsibility', 'appointments')");

        // A text that waits for its review because of its code goes on waiting, with a reason that still exists.
        foreach (var reason in new[] { "no_code", "wrong_code", "used_code", "expired_code", "too_many_codes" })
        {
            migrationBuilder.UpdateData(
                schema: "sms",
                table: "messages",
                keyColumn: "reason",
                keyValue: reason,
                column: "reason",
                value: "unclear");
        }
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "verifications_state",
            schema: "sms",
            table: "verifications");

        migrationBuilder.DropCheckConstraint(
            name: "consents_purpose",
            schema: "sms",
            table: "consents");

        migrationBuilder.DropColumn(
            name: "reading",
            schema: "sms",
            table: "phones");

        migrationBuilder.AddColumn<string>(
            name: "country",
            schema: "sms",
            table: "lines",
            type: "character varying(2)",
            maxLength: 2,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "item_version",
            schema: "sms",
            table: "conversations",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "last_utc",
            schema: "sms",
            table: "contacts",
            type: "timestamp with time zone",
            nullable: false,
            defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

        migrationBuilder.CreateTable(
            name: "codes",
            schema: "sms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                assignment_id = table.Column<Guid>(type: "uuid", nullable: false),
                conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                expires_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                facts = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                item_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                message_id = table.Column<Guid>(type: "uuid", nullable: false),
                revoked_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                sender = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                used_by = table.Column<Guid>(type: "uuid", nullable: true),
                used_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                user_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("codes_pkey", x => x.id);
                table.CheckConstraint("codes_action", "action IN ('item', 'invite', 'answer')");
                table.CheckConstraint("codes_role", "role IN ('owner', 'participant')");
                table.ForeignKey(
                    name: "codes_conversation_fkey",
                    column: x => x.conversation_id,
                    principalSchema: "sms",
                    principalTable: "conversations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.AddCheckConstraint(
            name: "verifications_state",
            schema: "sms",
            table: "verifications",
            sql: "state IN ('pending', 'approved', 'failed', 'expired', 'replaced')");

        migrationBuilder.AddCheckConstraint(
            name: "consents_purpose",
            schema: "sms",
            table: "consents",
            sql: "purpose IN ('verification', 'reminders', 'commands', 'forwarding', 'previews', 'appointments')");

        migrationBuilder.CreateIndex(
            name: "codes_conversation",
            schema: "sms",
            table: "codes",
            column: "conversation_id");

        migrationBuilder.CreateIndex(
            name: "codes_digest",
            schema: "sms",
            table: "codes",
            columns: new[] { "assignment_id", "digest" },
            unique: true);
    }
}
