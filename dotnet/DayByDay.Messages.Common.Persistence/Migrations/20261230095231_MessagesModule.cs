using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Messages.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261230095231_MessagesModule : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "reminders_item",
            schema: "sms",
            table: "reminders");

        migrationBuilder.DropIndex(
            name: "receipts_message",
            schema: "sms",
            table: "receipts");

        migrationBuilder.DropIndex(
            name: "participants_phone",
            schema: "sms",
            table: "participants");

        migrationBuilder.DropCheckConstraint(
            name: "messages_effect",
            schema: "sms",
            table: "messages");

        migrationBuilder.DropCheckConstraint(
            name: "messages_item",
            schema: "sms",
            table: "messages");

        migrationBuilder.DropCheckConstraint(
            name: "dispatches_use",
            schema: "sms",
            table: "dispatches");

        migrationBuilder.DropIndex(
            name: "conversations_open",
            schema: "sms",
            table: "conversations");

        migrationBuilder.DropIndex(
            name: "conversations_time",
            schema: "sms",
            table: "conversations");

        migrationBuilder.DropCheckConstraint(
            name: "conversations_kind",
            schema: "sms",
            table: "conversations");

        migrationBuilder.DropIndex(
            name: "attempts_message",
            schema: "sms",
            table: "attempts");

        migrationBuilder.DropColumn(
            name: "reading",
            schema: "sms",
            table: "phones");

        migrationBuilder.DropColumn(
            name: "sorting",
            schema: "sms",
            table: "phones");

        migrationBuilder.EnsureSchema(
            name: "messages");

        migrationBuilder.RenameTable(
            name: "verifications",
            schema: "sms",
            newName: "verifications",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "usage",
            schema: "sms",
            newName: "usage",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "transitions",
            schema: "sms",
            newName: "transitions",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "suppressions",
            schema: "sms",
            newName: "suppressions",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "reminders",
            schema: "sms",
            newName: "reminders",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "receipts",
            schema: "sms",
            newName: "receipts",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "phones",
            schema: "sms",
            newName: "phones",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "participants",
            schema: "sms",
            newName: "participants",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "migrations",
            schema: "sms",
            newName: "migrations",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "messages",
            schema: "sms",
            newName: "messages",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "links",
            schema: "sms",
            newName: "links",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "lines",
            schema: "sms",
            newName: "lines",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "installation",
            schema: "sms",
            newName: "installation",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "dispatches",
            schema: "sms",
            newName: "dispatches",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "counters",
            schema: "sms",
            newName: "counters",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "conversations",
            schema: "sms",
            newName: "conversations",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "contacts",
            schema: "sms",
            newName: "contacts",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "consents",
            schema: "sms",
            newName: "consents",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "attempts",
            schema: "sms",
            newName: "attempts",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "assignments",
            schema: "sms",
            newName: "assignments",
            newSchema: "messages");

        migrationBuilder.RenameColumn(
            name: "message_sid",
            schema: "messages",
            table: "receipts",
            newName: "external_id");

        migrationBuilder.AlterColumn<string>(
            name: "external_id",
            schema: "messages",
            table: "receipts",
            type: "character varying(200)",
            maxLength: 200,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(34)",
            oldMaxLength: 34);

        migrationBuilder.RenameColumn(
            name: "message_sid",
            schema: "messages",
            table: "attempts",
            newName: "external_id");

        migrationBuilder.AlterColumn<string>(
            name: "external_id",
            schema: "messages",
            table: "attempts",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(34)",
            oldMaxLength: 34,
            oldNullable: true);

        migrationBuilder.RenameColumn(
            name: "number",
            schema: "messages",
            table: "participants",
            newName: "address");

        migrationBuilder.AddColumn<string>(
            name: "channel",
            schema: "messages",
            table: "reminders",
            type: "character varying(8)",
            maxLength: 8,
            nullable: false,
            defaultValue: "sms");

        migrationBuilder.AddColumn<Guid>(
            name: "mailbox_id",
            schema: "messages",
            table: "reminders",
            type: "uuid",
            nullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "account",
            schema: "messages",
            table: "receipts",
            type: "character varying(64)",
            maxLength: 64,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(34)",
            oldMaxLength: 34);

        migrationBuilder.AddColumn<string>(
            name: "channel",
            schema: "messages",
            table: "receipts",
            type: "character varying(8)",
            maxLength: 8,
            nullable: false,
            defaultValue: "sms");

        migrationBuilder.AddColumn<Guid>(
            name: "mailbox_id",
            schema: "messages",
            table: "receipts",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "reason",
            schema: "messages",
            table: "receipts",
            type: "character varying(48)",
            maxLength: 48,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "channel",
            schema: "messages",
            table: "participants",
            type: "character varying(8)",
            maxLength: 8,
            nullable: false,
            defaultValue: "sms");

        migrationBuilder.AddColumn<string>(
            name: "channel",
            schema: "messages",
            table: "messages",
            type: "character varying(8)",
            maxLength: 8,
            nullable: false,
            defaultValue: "sms");

        migrationBuilder.AddColumn<Guid>(
            name: "parent_id",
            schema: "messages",
            table: "messages",
            type: "uuid",
            nullable: true);

        migrationBuilder.AlterColumn<Guid>(
            name: "assignment_id",
            schema: "messages",
            table: "dispatches",
            type: "uuid",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "uuid");

        migrationBuilder.AddColumn<Guid>(
            name: "mailbox_id",
            schema: "messages",
            table: "dispatches",
            type: "uuid",
            nullable: true);

        migrationBuilder.AlterColumn<Guid>(
            name: "assignment_id",
            schema: "messages",
            table: "conversations",
            type: "uuid",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "uuid");

        migrationBuilder.AddColumn<string>(
            name: "channel",
            schema: "messages",
            table: "conversations",
            type: "character varying(8)",
            maxLength: 8,
            nullable: false,
            defaultValue: "sms");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "last_utc",
            schema: "messages",
            table: "conversations",
            type: "timestamp with time zone",
            nullable: false,
            defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

        migrationBuilder.AddColumn<Guid>(
            name: "mailbox_id",
            schema: "messages",
            table: "conversations",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "thread_id",
            schema: "messages",
            table: "conversations",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "account",
            schema: "messages",
            table: "attempts",
            type: "character varying(64)",
            maxLength: 64,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(34)",
            oldMaxLength: 34);

        migrationBuilder.CreateTable(
            name: "attachments",
            schema: "messages",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                message_id = table.Column<Guid>(type: "uuid", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                content_type = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                size_bytes = table.Column<long>(type: "bigint", nullable: false),
                part_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("attachments_pkey", x => x.id);
                table.ForeignKey(
                    name: "attachments_message_fkey",
                    column: x => x.message_id,
                    principalSchema: "messages",
                    principalTable: "messages",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "mailboxes",
            schema: "messages",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                address = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                kept_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                kept_notice = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                watched_until_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                position = table.Column<string>(type: "text", nullable: true),
                check_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                checked_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                @checked = table.Column<int>(name: "checked", type: "integer", nullable: false),
                skipped = table.Column<int>(type: "integer", nullable: false),
                ignored = table.Column<int>(type: "integer", nullable: false),
                created = table.Column<int>(type: "integer", nullable: false),
                failed = table.Column<int>(type: "integer", nullable: false),
                error = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: true),
                disconnected_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                version = table.Column<int>(type: "integer", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("mailboxes_pkey", x => x.id);
                table.CheckConstraint("mailboxes_kept", "(kept_utc IS NULL) = (kept_notice IS NULL)");
            });

        migrationBuilder.CreateTable(
            name: "members",
            schema: "messages",
            columns: table => new
            {
                conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                participant_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                told_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                confirmed_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("members_pkey", x => new { x.conversation_id, x.participant_id });
                table.ForeignKey(
                    name: "members_conversation_fkey",
                    column: x => x.conversation_id,
                    principalSchema: "messages",
                    principalTable: "conversations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "members_participant_fkey",
                    column: x => x.participant_id,
                    principalSchema: "messages",
                    principalTable: "participants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "notifications",
            schema: "messages",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                item_kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                item_id = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                list_id = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                message_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                read_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("notifications_pkey", x => x.id);
                table.CheckConstraint("notifications_item", "(item_kind IS NULL) = (item_id IS NULL)");
                table.CheckConstraint("notifications_item_kind", "item_kind IN ('task', 'event')");
                table.CheckConstraint("notifications_kind", "kind IN ('record', 'decision')");
                table.ForeignKey(
                    name: "notifications_message_fkey",
                    column: x => x.message_id,
                    principalSchema: "messages",
                    principalTable: "messages",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "outcomes",
            schema: "messages",
            columns: table => new
            {
                message_id = table.Column<Guid>(type: "uuid", nullable: false),
                stage = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                actor = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                agent = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                reason = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: true),
                item_kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                item_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                prompt = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                started_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                finished_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("outcomes_pkey", x => new { x.message_id, x.stage });
                table.CheckConstraint("outcomes_actor", "actor IN ('rule', 'ai', 'user', 'assistant')");
                table.CheckConstraint("outcomes_item", "(item_kind IS NULL) = (item_id IS NULL)");
                table.CheckConstraint("outcomes_item_kind", "item_kind IN ('task', 'event')");
                table.ForeignKey(
                    name: "outcomes_message_fkey",
                    column: x => x.message_id,
                    principalSchema: "messages",
                    principalTable: "messages",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "preferences",
            schema: "messages",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                channel = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                account_id = table.Column<Guid>(type: "uuid", nullable: true),
                replies = table.Column<bool>(type: "boolean", nullable: true),
                matching = table.Column<bool>(type: "boolean", nullable: true),
                confirmations = table.Column<bool>(type: "boolean", nullable: true),
                actions = table.Column<bool>(type: "boolean", nullable: true),
                relay = table.Column<bool>(type: "boolean", nullable: true),
                sorting = table.Column<bool>(type: "boolean", nullable: true),
                creation = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                linking = table.Column<bool>(type: "boolean", nullable: true),
                suggestions = table.Column<bool>(type: "boolean", nullable: true),
                notices = table.Column<bool>(type: "boolean", nullable: true),
                task_list_id = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                zone = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                paused_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                allowed_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                allowed_notice = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                version = table.Column<int>(type: "integer", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("preferences_pkey", x => x.id);
                table.CheckConstraint("preferences_allowed", "allowed_utc IS NULL OR account_id IS NOT NULL");
                table.CheckConstraint("preferences_creation", "creation IN ('off', 'review', 'automatic')");
                table.CheckConstraint("preferences_scope", "channel IN ('', 'sms', 'email') AND (channel <> '' OR account_id IS NULL)");
            });

        migrationBuilder.CreateTable(
            name: "emails",
            schema: "messages",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                mailbox_id = table.Column<Guid>(type: "uuid", nullable: false),
                external_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                thread_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                draft_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                header_id = table.Column<string>(type: "text", nullable: false),
                header_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                reference_ids = table.Column<string>(type: "text", nullable: false),
                subject = table.Column<string>(type: "text", nullable: false),
                sender = table.Column<string>(type: "text", nullable: false),
                sender_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                reply_to = table.Column<string>(type: "text", nullable: false),
                to_list = table.Column<string>(type: "text", nullable: false),
                cc_list = table.Column<string>(type: "text", nullable: false),
                bcc_list = table.Column<string>(type: "text", nullable: false),
                nature = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                verified = table.Column<bool>(type: "boolean", nullable: false),
                kept = table.Column<bool>(type: "boolean", nullable: false),
                shortened = table.Column<bool>(type: "boolean", nullable: false),
                seen = table.Column<bool>(type: "boolean", nullable: false),
                starred = table.Column<bool>(type: "boolean", nullable: false),
                inbox = table.Column<bool>(type: "boolean", nullable: false),
                spam = table.Column<bool>(type: "boolean", nullable: false),
                trashed = table.Column<bool>(type: "boolean", nullable: false),
                flagged_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                missing_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                content_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                content_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                content_secret = table.Column<string>(type: "text", nullable: true),
                saved_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("emails_pkey", x => x.id);
                table.CheckConstraint("emails_nature", "nature IN ('person', 'automatic', 'list', 'calendar', 'away', 'bounce')");
                table.ForeignKey(
                    name: "emails_mailbox_fkey",
                    column: x => x.mailbox_id,
                    principalSchema: "messages",
                    principalTable: "mailboxes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "emails_message_fkey",
                    column: x => x.id,
                    principalSchema: "messages",
                    principalTable: "messages",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "imports",
            schema: "messages",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                mailbox_id = table.Column<Guid>(type: "uuid", nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                phase = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                since_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                until_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                cursor = table.Column<string>(type: "text", nullable: true),
                found = table.Column<int>(type: "integer", nullable: false),
                saved = table.Column<int>(type: "integer", nullable: false),
                known = table.Column<int>(type: "integer", nullable: false),
                skipped = table.Column<int>(type: "integer", nullable: false),
                missing = table.Column<int>(type: "integer", nullable: false),
                linked = table.Column<int>(type: "integer", nullable: false),
                failures = table.Column<int>(type: "integer", nullable: false),
                error = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: true),
                next_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                version = table.Column<int>(type: "integer", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                finished_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("imports_pkey", x => x.id);
                table.CheckConstraint("imports_phase", "phase IN ('messages', 'drafts', 'records')");
                table.CheckConstraint("imports_state", "state IN ('waiting', 'running', 'done', 'cancelled', 'failed')");
                table.ForeignKey(
                    name: "imports_mailbox_fkey",
                    column: x => x.mailbox_id,
                    principalSchema: "messages",
                    principalTable: "mailboxes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_reminders_mailbox_id",
            schema: "messages",
            table: "reminders",
            column: "mailbox_id");

        migrationBuilder.CreateIndex(
            name: "reminders_item",
            schema: "messages",
            table: "reminders",
            columns: new[] { "user_id", "item_kind", "item_id", "channel" },
            unique: true);

        migrationBuilder.AddCheckConstraint(
            name: "reminders_channel",
            schema: "messages",
            table: "reminders",
            sql: "(channel = 'sms' AND mailbox_id IS NULL) OR (channel = 'email' AND mailbox_id IS NOT NULL)");

        migrationBuilder.CreateIndex(
            name: "IX_receipts_mailbox_id",
            schema: "messages",
            table: "receipts",
            column: "mailbox_id");

        migrationBuilder.CreateIndex(
            name: "receipts_message",
            schema: "messages",
            table: "receipts",
            columns: new[] { "provider", "account", "external_id" },
            unique: true);

        migrationBuilder.AddCheckConstraint(
            name: "receipts_channel",
            schema: "messages",
            table: "receipts",
            sql: "channel IN ('sms', 'email')");

        migrationBuilder.CreateIndex(
            name: "participants_address",
            schema: "messages",
            table: "participants",
            columns: new[] { "user_id", "channel", "digest" },
            unique: true,
            filter: "removed_utc IS NULL");

        migrationBuilder.AddCheckConstraint(
            name: "participants_channel",
            schema: "messages",
            table: "participants",
            sql: "channel IN ('sms', 'email')");

        migrationBuilder.AddCheckConstraint(
            name: "messages_channel",
            schema: "messages",
            table: "messages",
            sql: "channel IN ('sms', 'email')");

        migrationBuilder.AddCheckConstraint(
            name: "messages_effect",
            schema: "messages",
            table: "messages",
            sql: "effect IN ('created', 'linked', 'offered', 'suggested', 'applied', 'dismissed')");

        migrationBuilder.AddCheckConstraint(
            name: "messages_item",
            schema: "messages",
            table: "messages",
            sql: "(item_kind IS NULL) = (item_id IS NULL) AND (CASE WHEN effect IS NULL OR effect = 'offered' THEN item_id IS NULL WHEN effect = 'dismissed' THEN true ELSE item_id IS NOT NULL END)");

        migrationBuilder.CreateIndex(
            name: "IX_dispatches_mailbox_id",
            schema: "messages",
            table: "dispatches",
            column: "mailbox_id");

        migrationBuilder.AddCheckConstraint(
            name: "dispatches_account",
            schema: "messages",
            table: "dispatches",
            sql: "(assignment_id IS NULL) <> (mailbox_id IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "dispatches_use",
            schema: "messages",
            table: "dispatches",
            sql: "use IN ('reminders', 'notifications', 'appointments', 'replies', 'control', 'email')");

        migrationBuilder.CreateIndex(
            name: "conversations_open",
            schema: "messages",
            table: "conversations",
            columns: new[] { "user_id", "item_kind", "item_id", "participant_id" },
            unique: true,
            filter: "state = 'open' AND channel = 'sms'")
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "conversations_thread",
            schema: "messages",
            table: "conversations",
            columns: new[] { "mailbox_id", "thread_id" },
            unique: true,
            filter: "thread_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "conversations_time",
            schema: "messages",
            table: "conversations",
            columns: new[] { "user_id", "last_utc", "id" });

        migrationBuilder.AddCheckConstraint(
            name: "conversations_account",
            schema: "messages",
            table: "conversations",
            sql: "(channel = 'sms' AND assignment_id IS NOT NULL AND mailbox_id IS NULL) OR (channel = 'email' AND assignment_id IS NULL AND mailbox_id IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "conversations_kind",
            schema: "messages",
            table: "conversations",
            sql: "(kind = 'personal' AND participant_id IS NULL) OR (kind = 'guest' AND (participant_id IS NOT NULL OR channel = 'email'))");

        migrationBuilder.CreateIndex(
            name: "attempts_message",
            schema: "messages",
            table: "attempts",
            columns: new[] { "provider", "account", "external_id" },
            unique: true,
            filter: "external_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "attachments_position",
            schema: "messages",
            table: "attachments",
            columns: new[] { "message_id", "position" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "emails_draft",
            schema: "messages",
            table: "emails",
            columns: new[] { "mailbox_id", "draft_id" },
            unique: true,
            filter: "draft_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "emails_header",
            schema: "messages",
            table: "emails",
            columns: new[] { "user_id", "header_digest" },
            filter: "header_digest IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "emails_message",
            schema: "messages",
            table: "emails",
            columns: new[] { "mailbox_id", "external_id" },
            unique: true,
            filter: "external_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "imports_active",
            schema: "messages",
            table: "imports",
            column: "mailbox_id",
            unique: true,
            filter: "state IN ('waiting', 'running')");

        migrationBuilder.CreateIndex(
            name: "mailboxes_address",
            schema: "messages",
            table: "mailboxes",
            columns: new[] { "user_id", "provider", "address" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "mailboxes_check",
            schema: "messages",
            table: "mailboxes",
            column: "check_utc",
            filter: "check_utc IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_members_participant_id",
            schema: "messages",
            table: "members",
            column: "participant_id");

        migrationBuilder.CreateIndex(
            name: "members_participant",
            schema: "messages",
            table: "members",
            columns: new[] { "user_id", "participant_id" });

        migrationBuilder.CreateIndex(
            name: "notifications_message",
            schema: "messages",
            table: "notifications",
            columns: new[] { "message_id", "kind" },
            unique: true,
            filter: "message_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "notifications_time",
            schema: "messages",
            table: "notifications",
            columns: new[] { "user_id", "created_utc" });

        migrationBuilder.CreateIndex(
            name: "outcomes_open",
            schema: "messages",
            table: "outcomes",
            column: "started_utc",
            filter: "finished_utc IS NULL");

        migrationBuilder.CreateIndex(
            name: "outcomes_time",
            schema: "messages",
            table: "outcomes",
            columns: new[] { "user_id", "started_utc" });

        migrationBuilder.CreateIndex(
            name: "preferences_scope",
            schema: "messages",
            table: "preferences",
            columns: new[] { "user_id", "channel", "account_id" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.AddForeignKey(
            name: "conversations_mailbox_fkey",
            schema: "messages",
            table: "conversations",
            column: "mailbox_id",
            principalSchema: "messages",
            principalTable: "mailboxes",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "dispatches_mailbox_fkey",
            schema: "messages",
            table: "dispatches",
            column: "mailbox_id",
            principalSchema: "messages",
            principalTable: "mailboxes",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "receipts_mailbox_fkey",
            schema: "messages",
            table: "receipts",
            column: "mailbox_id",
            principalSchema: "messages",
            principalTable: "mailboxes",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "reminders_mailbox_fkey",
            schema: "messages",
            table: "reminders",
            column: "mailbox_id",
            principalSchema: "messages",
            principalTable: "mailboxes",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        // Nothing is left in it. PostgreSQL refuses to drop a schema that still holds something.
        migrationBuilder.DropSchema(
            name: "sms");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "conversations_mailbox_fkey",
            schema: "messages",
            table: "conversations");

        migrationBuilder.DropForeignKey(
            name: "dispatches_mailbox_fkey",
            schema: "messages",
            table: "dispatches");

        migrationBuilder.DropForeignKey(
            name: "receipts_mailbox_fkey",
            schema: "messages",
            table: "receipts");

        migrationBuilder.DropForeignKey(
            name: "reminders_mailbox_fkey",
            schema: "messages",
            table: "reminders");

        migrationBuilder.DropTable(
            name: "attachments",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "emails",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "imports",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "members",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "notifications",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "outcomes",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "preferences",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "mailboxes",
            schema: "messages");

        migrationBuilder.DropIndex(
            name: "IX_reminders_mailbox_id",
            schema: "messages",
            table: "reminders");

        migrationBuilder.DropIndex(
            name: "reminders_item",
            schema: "messages",
            table: "reminders");

        migrationBuilder.DropCheckConstraint(
            name: "reminders_channel",
            schema: "messages",
            table: "reminders");

        migrationBuilder.DropIndex(
            name: "IX_receipts_mailbox_id",
            schema: "messages",
            table: "receipts");

        migrationBuilder.DropIndex(
            name: "receipts_message",
            schema: "messages",
            table: "receipts");

        migrationBuilder.DropCheckConstraint(
            name: "receipts_channel",
            schema: "messages",
            table: "receipts");

        migrationBuilder.DropIndex(
            name: "participants_address",
            schema: "messages",
            table: "participants");

        migrationBuilder.DropCheckConstraint(
            name: "participants_channel",
            schema: "messages",
            table: "participants");

        migrationBuilder.DropCheckConstraint(
            name: "messages_channel",
            schema: "messages",
            table: "messages");

        migrationBuilder.DropCheckConstraint(
            name: "messages_effect",
            schema: "messages",
            table: "messages");

        migrationBuilder.DropCheckConstraint(
            name: "messages_item",
            schema: "messages",
            table: "messages");

        migrationBuilder.DropIndex(
            name: "IX_dispatches_mailbox_id",
            schema: "messages",
            table: "dispatches");

        migrationBuilder.DropCheckConstraint(
            name: "dispatches_account",
            schema: "messages",
            table: "dispatches");

        migrationBuilder.DropCheckConstraint(
            name: "dispatches_use",
            schema: "messages",
            table: "dispatches");

        migrationBuilder.DropIndex(
            name: "conversations_open",
            schema: "messages",
            table: "conversations");

        migrationBuilder.DropIndex(
            name: "conversations_thread",
            schema: "messages",
            table: "conversations");

        migrationBuilder.DropIndex(
            name: "conversations_time",
            schema: "messages",
            table: "conversations");

        migrationBuilder.DropCheckConstraint(
            name: "conversations_account",
            schema: "messages",
            table: "conversations");

        migrationBuilder.DropCheckConstraint(
            name: "conversations_kind",
            schema: "messages",
            table: "conversations");

        migrationBuilder.DropIndex(
            name: "attempts_message",
            schema: "messages",
            table: "attempts");

        migrationBuilder.DropColumn(
            name: "channel",
            schema: "messages",
            table: "reminders");

        migrationBuilder.DropColumn(
            name: "mailbox_id",
            schema: "messages",
            table: "reminders");

        migrationBuilder.DropColumn(
            name: "channel",
            schema: "messages",
            table: "receipts");

        migrationBuilder.DropColumn(
            name: "mailbox_id",
            schema: "messages",
            table: "receipts");

        migrationBuilder.DropColumn(
            name: "reason",
            schema: "messages",
            table: "receipts");

        migrationBuilder.DropColumn(
            name: "channel",
            schema: "messages",
            table: "participants");

        migrationBuilder.DropColumn(
            name: "channel",
            schema: "messages",
            table: "messages");

        migrationBuilder.DropColumn(
            name: "parent_id",
            schema: "messages",
            table: "messages");

        migrationBuilder.DropColumn(
            name: "mailbox_id",
            schema: "messages",
            table: "dispatches");

        migrationBuilder.DropColumn(
            name: "channel",
            schema: "messages",
            table: "conversations");

        migrationBuilder.DropColumn(
            name: "last_utc",
            schema: "messages",
            table: "conversations");

        migrationBuilder.DropColumn(
            name: "mailbox_id",
            schema: "messages",
            table: "conversations");

        migrationBuilder.DropColumn(
            name: "thread_id",
            schema: "messages",
            table: "conversations");

        migrationBuilder.AlterColumn<string>(
            name: "external_id",
            schema: "messages",
            table: "receipts",
            type: "character varying(34)",
            maxLength: 34,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(200)",
            oldMaxLength: 200);

        migrationBuilder.RenameColumn(
            name: "external_id",
            schema: "messages",
            table: "receipts",
            newName: "message_sid");

        migrationBuilder.AlterColumn<string>(
            name: "external_id",
            schema: "messages",
            table: "attempts",
            type: "character varying(34)",
            maxLength: 34,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(200)",
            oldMaxLength: 200,
            oldNullable: true);

        migrationBuilder.RenameColumn(
            name: "external_id",
            schema: "messages",
            table: "attempts",
            newName: "message_sid");

        migrationBuilder.EnsureSchema(
            name: "sms");

        migrationBuilder.RenameTable(
            name: "verifications",
            schema: "messages",
            newName: "verifications",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "usage",
            schema: "messages",
            newName: "usage",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "transitions",
            schema: "messages",
            newName: "transitions",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "suppressions",
            schema: "messages",
            newName: "suppressions",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "reminders",
            schema: "messages",
            newName: "reminders",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "receipts",
            schema: "messages",
            newName: "receipts",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "phones",
            schema: "messages",
            newName: "phones",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "participants",
            schema: "messages",
            newName: "participants",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "migrations",
            schema: "messages",
            newName: "migrations",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "messages",
            schema: "messages",
            newName: "messages",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "links",
            schema: "messages",
            newName: "links",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "lines",
            schema: "messages",
            newName: "lines",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "installation",
            schema: "messages",
            newName: "installation",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "dispatches",
            schema: "messages",
            newName: "dispatches",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "counters",
            schema: "messages",
            newName: "counters",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "conversations",
            schema: "messages",
            newName: "conversations",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "contacts",
            schema: "messages",
            newName: "contacts",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "consents",
            schema: "messages",
            newName: "consents",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "attempts",
            schema: "messages",
            newName: "attempts",
            newSchema: "sms");

        migrationBuilder.RenameTable(
            name: "assignments",
            schema: "messages",
            newName: "assignments",
            newSchema: "sms");

        migrationBuilder.RenameColumn(
            name: "address",
            schema: "sms",
            table: "participants",
            newName: "number");

        migrationBuilder.AlterColumn<string>(
            name: "account",
            schema: "sms",
            table: "receipts",
            type: "character varying(34)",
            maxLength: 34,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(64)",
            oldMaxLength: 64);

        migrationBuilder.AddColumn<bool>(
            name: "reading",
            schema: "sms",
            table: "phones",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "sorting",
            schema: "sms",
            table: "phones",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AlterColumn<Guid>(
            name: "assignment_id",
            schema: "sms",
            table: "dispatches",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldNullable: true);

        migrationBuilder.AlterColumn<Guid>(
            name: "assignment_id",
            schema: "sms",
            table: "conversations",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "account",
            schema: "sms",
            table: "attempts",
            type: "character varying(34)",
            maxLength: 34,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(64)",
            oldMaxLength: 64);

        migrationBuilder.CreateIndex(
            name: "reminders_item",
            schema: "sms",
            table: "reminders",
            columns: new[] { "user_id", "item_kind", "item_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "receipts_message",
            schema: "sms",
            table: "receipts",
            columns: new[] { "provider", "account", "message_sid" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "participants_phone",
            schema: "sms",
            table: "participants",
            columns: new[] { "user_id", "digest" },
            unique: true,
            filter: "removed_utc IS NULL");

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
            name: "dispatches_use",
            schema: "sms",
            table: "dispatches",
            sql: "use IN ('reminders', 'notifications', 'appointments', 'replies', 'control')");

        migrationBuilder.CreateIndex(
            name: "conversations_open",
            schema: "sms",
            table: "conversations",
            columns: new[] { "user_id", "item_kind", "item_id", "participant_id" },
            unique: true,
            filter: "state = 'open'")
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "conversations_time",
            schema: "sms",
            table: "conversations",
            columns: new[] { "user_id", "updated_utc", "id" });

        migrationBuilder.AddCheckConstraint(
            name: "conversations_kind",
            schema: "sms",
            table: "conversations",
            sql: "(kind = 'personal' AND participant_id IS NULL) OR (kind = 'guest' AND participant_id IS NOT NULL)");

        migrationBuilder.CreateIndex(
            name: "attempts_message",
            schema: "sms",
            table: "attempts",
            columns: new[] { "provider", "account", "message_sid" },
            unique: true,
            filter: "message_sid IS NOT NULL");
    }
}
