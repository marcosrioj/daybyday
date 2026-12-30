using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Messages.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229003001_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "sms");

        migrationBuilder.CreateTable(
            name: "contacts",
            schema: "sms",
            columns: table => new
            {
                line_id = table.Column<Guid>(type: "uuid", nullable: false),
                generation = table.Column<int>(type: "integer", nullable: false),
                recipient = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("contacts_pkey", x => new { x.line_id, x.generation, x.recipient });
            });

        migrationBuilder.CreateTable(
            name: "counters",
            schema: "sms",
            columns: table => new
            {
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                subject = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                window_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                count = table.Column<int>(type: "integer", nullable: false),
                expires_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("counters_pkey", x => new { x.kind, x.subject, x.window_utc });
            });

        migrationBuilder.CreateTable(
            name: "installation",
            schema: "sms",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                identity = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                held_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                inbound_checked_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("installation_pkey", x => x.id);
                table.CheckConstraint("installation_single", "id = 1");
            });

        migrationBuilder.CreateTable(
            name: "lines",
            schema: "sms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                label = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                phone = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                phone_sid = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false),
                service_sid = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false),
                country = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                generation = table.Column<int>(type: "integer", nullable: false),
                quarantine_until_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                registration = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                registration_reference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                registration_checked_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                opt_out_ready = table.Column<bool>(type: "boolean", nullable: false),
                opt_out_checked_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_inbound_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_status_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                version = table.Column<int>(type: "integer", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("lines_pkey", x => x.id);
                table.CheckConstraint("lines_generation", "generation >= 1");
                table.CheckConstraint("lines_provider", "provider IN ('twilio', 'simulated')");
                table.CheckConstraint("lines_registration", "registration IN ('unverified', 'pending', 'approved', 'not_required', 'rejected')");
                table.CheckConstraint("lines_status", "status IN ('active', 'suspended', 'retired')");
            });

        migrationBuilder.CreateTable(
            name: "migrations",
            schema: "sms",
            columns: table => new
            {
                version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("migrations_pkey", x => x.version);
            });

        migrationBuilder.CreateTable(
            name: "participants",
            schema: "sms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                number = table.Column<string>(type: "text", nullable: false),
                digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                removed_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                version = table.Column<int>(type: "integer", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("participants_pkey", x => x.id);
                table.CheckConstraint("participants_language", "language IN ('en', 'fr')");
            });

        migrationBuilder.CreateTable(
            name: "phones",
            schema: "sms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                number = table.Column<string>(type: "text", nullable: false),
                digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                sender_name = table.Column<string>(type: "text", nullable: false),
                zone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                quiet_from = table.Column<int>(type: "integer", nullable: false),
                quiet_to = table.Column<int>(type: "integer", nullable: false),
                day_minute = table.Column<int>(type: "integer", nullable: false),
                lead_minutes = table.Column<int>(type: "integer", nullable: false),
                reminders = table.Column<bool>(type: "boolean", nullable: false),
                commands = table.Column<bool>(type: "boolean", nullable: false),
                forwarding = table.Column<bool>(type: "boolean", nullable: false),
                previews = table.Column<bool>(type: "boolean", nullable: false),
                paused_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                verified_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                revoked_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                version = table.Column<int>(type: "integer", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("phones_pkey", x => x.id);
                table.CheckConstraint("phones_lead", "lead_minutes BETWEEN 0 AND 20160");
                table.CheckConstraint("phones_minutes", "quiet_from BETWEEN 0 AND 1439 AND quiet_to BETWEEN 0 AND 1439 AND day_minute BETWEEN 0 AND 1439");
            });

        migrationBuilder.CreateTable(
            name: "receipts",
            schema: "sms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: true),
                assignment_id = table.Column<Guid>(type: "uuid", nullable: true),
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                account = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false),
                message_sid = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false),
                line_id = table.Column<Guid>(type: "uuid", nullable: true),
                sender = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                control = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                payload = table.Column<byte[]>(type: "bytea", nullable: true),
                segments = table.Column<int>(type: "integer", nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                finished_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("receipts_pkey", x => x.id);
                table.CheckConstraint("receipts_control", "control IN ('stop', 'start', 'help')");
                table.CheckConstraint("receipts_owner", "user_id IS NOT NULL OR payload IS NULL");
                table.CheckConstraint("receipts_state", "state IN ('waiting', 'done', 'dropped')");
            });

        migrationBuilder.CreateTable(
            name: "reminders",
            schema: "sms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                item_kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                item_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                lead_minutes = table.Column<int>(type: "integer", nullable: true),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                round = table.Column<int>(type: "integer", nullable: false),
                due_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                announced_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                snoozed_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                message_id = table.Column<Guid>(type: "uuid", nullable: true),
                check_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("reminders_pkey", x => x.id);
                table.CheckConstraint("reminders_item_kind", "item_kind IN ('task', 'event')");
                table.CheckConstraint("reminders_lead", "lead_minutes BETWEEN 0 AND 20160");
                table.CheckConstraint("reminders_state", "state IN ('active', 'ended')");
            });

        migrationBuilder.CreateTable(
            name: "suppressions",
            schema: "sms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                service_sid = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false),
                recipient = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                reason = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                lifted_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("suppressions_pkey", x => x.id);
                table.CheckConstraint("suppressions_reason", "reason IN ('stop', 'withdrawal', 'provider')");
            });

        migrationBuilder.CreateTable(
            name: "usage",
            schema: "sms",
            columns: table => new
            {
                day = table.Column<DateOnly>(type: "date", nullable: false),
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                category = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                units = table.Column<long>(type: "bigint", nullable: false),
                estimated_micros = table.Column<long>(type: "bigint", nullable: false),
                settled_micros = table.Column<long>(type: "bigint", nullable: false),
                actual_micros = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("usage_pkey", x => new { x.day, x.provider, x.category, x.currency });
                table.CheckConstraint("usage_category", "category IN ('outbound', 'carrier', 'inbound', 'number', 'verification', 'registration')");
            });

        migrationBuilder.CreateTable(
            name: "verifications",
            schema: "sms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                number = table.Column<string>(type: "text", nullable: false),
                digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                reference = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: true),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                checks = table.Column<int>(type: "integer", nullable: false),
                sends = table.Column<int>(type: "integer", nullable: false),
                sent_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                finished_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("verifications_pkey", x => x.id);
                table.CheckConstraint("verifications_state", "state IN ('pending', 'approved', 'failed', 'expired', 'replaced')");
            });

        migrationBuilder.CreateTable(
            name: "assignments",
            schema: "sms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                line_id = table.Column<Guid>(type: "uuid", nullable: false),
                generation = table.Column<int>(type: "integer", nullable: false),
                suspended_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ended_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("assignments_pkey", x => x.id);
                table.ForeignKey(
                    name: "assignments_line_fkey",
                    column: x => x.line_id,
                    principalSchema: "sms",
                    principalTable: "lines",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "consents",
            schema: "sms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                participant_id = table.Column<Guid>(type: "uuid", nullable: true),
                recipient = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                line_id = table.Column<Guid>(type: "uuid", nullable: true),
                generation = table.Column<int>(type: "integer", nullable: false),
                purpose = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                granted = table.Column<bool>(type: "boolean", nullable: false),
                method = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                evidence = table.Column<string>(type: "text", nullable: true),
                notice = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                obtained_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                recorded_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("consents_pkey", x => x.id);
                table.CheckConstraint("consents_method", "method IN ('web', 'form', 'email', 'message', 'reply', 'spoken')");
                table.CheckConstraint("consents_purpose", "purpose IN ('verification', 'reminders', 'commands', 'forwarding', 'previews', 'appointments')");
                table.CheckConstraint("consents_written", "NOT granted OR method <> 'spoken'");
                table.ForeignKey(
                    name: "consents_participant_fkey",
                    column: x => x.participant_id,
                    principalSchema: "sms",
                    principalTable: "participants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "conversations",
            schema: "sms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                participant_id = table.Column<Guid>(type: "uuid", nullable: true),
                assignment_id = table.Column<Guid>(type: "uuid", nullable: false),
                item_kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                item_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                title = table.Column<string>(type: "text", nullable: false),
                start_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                item_date = table.Column<DateOnly>(type: "date", nullable: true),
                item_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                facts = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                confirmed_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                introduced_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                needs_review = table.Column<bool>(type: "boolean", nullable: false),
                unread = table.Column<int>(type: "integer", nullable: false),
                expires_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("conversations_pkey", x => x.id);
                table.CheckConstraint("conversations_item_kind", "item_kind IN ('task', 'event')");
                table.CheckConstraint("conversations_kind", "(kind = 'personal' AND participant_id IS NULL) OR (kind = 'guest' AND participant_id IS NOT NULL)");
                table.CheckConstraint("conversations_state", "state IN ('open', 'closed')");
                table.ForeignKey(
                    name: "conversations_assignment_fkey",
                    column: x => x.assignment_id,
                    principalSchema: "sms",
                    principalTable: "assignments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "conversations_participant_fkey",
                    column: x => x.participant_id,
                    principalSchema: "sms",
                    principalTable: "participants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "codes",
            schema: "sms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                assignment_id = table.Column<Guid>(type: "uuid", nullable: false),
                digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                sender = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                message_id = table.Column<Guid>(type: "uuid", nullable: false),
                item_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                facts = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                expires_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                used_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                used_by = table.Column<Guid>(type: "uuid", nullable: true),
                revoked_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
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

        migrationBuilder.CreateTable(
            name: "messages",
            schema: "sms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                conversation_id = table.Column<Guid>(type: "uuid", nullable: true),
                participant_id = table.Column<Guid>(type: "uuid", nullable: true),
                receipt_id = table.Column<Guid>(type: "uuid", nullable: true),
                direction = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                leg = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                body = table.Column<string>(type: "text", nullable: false),
                include_title = table.Column<bool>(type: "boolean", nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                segments = table.Column<int>(type: "integer", nullable: false),
                currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                estimate_micros = table.Column<long>(type: "bigint", nullable: false),
                price_micros = table.Column<long>(type: "bigint", nullable: true),
                source = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                agent = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                needs_review = table.Column<bool>(type: "boolean", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                accepted_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                delivered_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("messages_pkey", x => x.id);
                table.CheckConstraint("messages_direction", "direction IN ('in', 'out')");
                table.CheckConstraint("messages_leg", "leg IN ('owner', 'participant')");
                table.CheckConstraint("messages_state", "state IN ('draft', 'pending', 'accepted', 'sent', 'delivered', 'failed', 'expired', 'suppressed', 'unknown', 'cancelled', 'received')");
                table.ForeignKey(
                    name: "messages_conversation_fkey",
                    column: x => x.conversation_id,
                    principalSchema: "sms",
                    principalTable: "conversations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "dispatches",
            schema: "sms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                key = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                purpose = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                use = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                assignment_id = table.Column<Guid>(type: "uuid", nullable: false),
                recipient = table.Column<string>(type: "text", nullable: false),
                destination = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                facts = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                not_before_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                claim_id = table.Column<Guid>(type: "uuid", nullable: true),
                claimed_until_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("dispatches_pkey", x => x.id);
                table.CheckConstraint("dispatches_state", "state IN ('queued', 'claimed', 'sending', 'done')");
                table.CheckConstraint("dispatches_use", "use IN ('reminders', 'notifications', 'appointments', 'replies', 'control')");
                table.ForeignKey(
                    name: "dispatches_message_fkey",
                    column: x => x.id,
                    principalSchema: "sms",
                    principalTable: "messages",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "attempts",
            schema: "sms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                dispatch_id = table.Column<Guid>(type: "uuid", nullable: false),
                reference = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                account = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false),
                message_sid = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: true),
                status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                error_code = table.Column<int>(type: "integer", nullable: true),
                conflicted = table.Column<bool>(type: "boolean", nullable: false),
                outbound_micros = table.Column<long>(type: "bigint", nullable: false),
                carrier_micros = table.Column<long>(type: "bigint", nullable: false),
                settled = table.Column<bool>(type: "boolean", nullable: false),
                checks = table.Column<int>(type: "integer", nullable: false),
                next_check_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("attempts_pkey", x => x.id);
                table.ForeignKey(
                    name: "attempts_dispatch_fkey",
                    column: x => x.dispatch_id,
                    principalSchema: "sms",
                    principalTable: "dispatches",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "transitions",
            schema: "sms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                attempt_id = table.Column<Guid>(type: "uuid", nullable: false),
                status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                error_code = table.Column<int>(type: "integer", nullable: true),
                time_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("transitions_pkey", x => x.id);
                table.CheckConstraint("transitions_source", "source IN ('request', 'callback', 'check')");
                table.ForeignKey(
                    name: "transitions_attempt_fkey",
                    column: x => x.attempt_id,
                    principalSchema: "sms",
                    principalTable: "attempts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.InsertData(
            schema: "sms",
            table: "migrations",
            column: "version",
            value: 2);

        migrationBuilder.CreateIndex(
            name: "assignments_generation",
            schema: "sms",
            table: "assignments",
            columns: new[] { "line_id", "generation" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "assignments_line_open",
            schema: "sms",
            table: "assignments",
            column: "line_id",
            unique: true,
            filter: "ended_utc IS NULL");

        migrationBuilder.CreateIndex(
            name: "assignments_user_open",
            schema: "sms",
            table: "assignments",
            column: "user_id",
            unique: true,
            filter: "ended_utc IS NULL");

        migrationBuilder.CreateIndex(
            name: "attempts_check",
            schema: "sms",
            table: "attempts",
            column: "next_check_utc",
            filter: "next_check_utc IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "attempts_dispatch",
            schema: "sms",
            table: "attempts",
            column: "dispatch_id");

        migrationBuilder.CreateIndex(
            name: "attempts_message",
            schema: "sms",
            table: "attempts",
            columns: new[] { "provider", "account", "message_sid" },
            unique: true,
            filter: "message_sid IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "attempts_reference",
            schema: "sms",
            table: "attempts",
            column: "reference",
            unique: true);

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

        migrationBuilder.CreateIndex(
            name: "consents_latest",
            schema: "sms",
            table: "consents",
            columns: new[] { "user_id", "recipient", "purpose", "recorded_utc" });

        migrationBuilder.CreateIndex(
            name: "IX_consents_participant_id",
            schema: "sms",
            table: "consents",
            column: "participant_id");

        migrationBuilder.CreateIndex(
            name: "contacts_recipient",
            schema: "sms",
            table: "contacts",
            columns: new[] { "line_id", "recipient" });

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

        migrationBuilder.CreateIndex(
            name: "IX_conversations_assignment_id",
            schema: "sms",
            table: "conversations",
            column: "assignment_id");

        migrationBuilder.CreateIndex(
            name: "IX_conversations_participant_id",
            schema: "sms",
            table: "conversations",
            column: "participant_id");

        migrationBuilder.CreateIndex(
            name: "counters_expiry",
            schema: "sms",
            table: "counters",
            column: "expires_utc");

        migrationBuilder.CreateIndex(
            name: "dispatches_due",
            schema: "sms",
            table: "dispatches",
            column: "not_before_utc",
            filter: "state IN ('queued', 'claimed')");

        migrationBuilder.CreateIndex(
            name: "dispatches_key",
            schema: "sms",
            table: "dispatches",
            columns: new[] { "user_id", "key" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "lines_phone",
            schema: "sms",
            table: "lines",
            column: "phone",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "lines_phone_sid",
            schema: "sms",
            table: "lines",
            column: "phone_sid",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_messages_conversation_id",
            schema: "sms",
            table: "messages",
            column: "conversation_id");

        migrationBuilder.CreateIndex(
            name: "messages_conversation",
            schema: "sms",
            table: "messages",
            columns: new[] { "user_id", "conversation_id", "created_utc" });

        migrationBuilder.CreateIndex(
            name: "messages_receipt",
            schema: "sms",
            table: "messages",
            column: "receipt_id",
            unique: true,
            filter: "receipt_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "messages_review",
            schema: "sms",
            table: "messages",
            columns: new[] { "user_id", "created_utc" },
            filter: "needs_review");

        migrationBuilder.CreateIndex(
            name: "participants_phone",
            schema: "sms",
            table: "participants",
            columns: new[] { "user_id", "digest" },
            unique: true,
            filter: "removed_utc IS NULL");

        migrationBuilder.CreateIndex(
            name: "phones_digest",
            schema: "sms",
            table: "phones",
            column: "digest");

        migrationBuilder.CreateIndex(
            name: "phones_user_active",
            schema: "sms",
            table: "phones",
            column: "user_id",
            unique: true,
            filter: "revoked_utc IS NULL");

        migrationBuilder.CreateIndex(
            name: "receipts_message",
            schema: "sms",
            table: "receipts",
            columns: new[] { "provider", "account", "message_sid" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "receipts_time",
            schema: "sms",
            table: "receipts",
            column: "created_utc");

        migrationBuilder.CreateIndex(
            name: "receipts_user",
            schema: "sms",
            table: "receipts",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "receipts_waiting",
            schema: "sms",
            table: "receipts",
            columns: new[] { "state", "next_attempt_utc" });

        migrationBuilder.CreateIndex(
            name: "reminders_check",
            schema: "sms",
            table: "reminders",
            column: "check_utc",
            filter: "state = 'active'");

        migrationBuilder.CreateIndex(
            name: "reminders_item",
            schema: "sms",
            table: "reminders",
            columns: new[] { "user_id", "item_kind", "item_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "suppressions_active",
            schema: "sms",
            table: "suppressions",
            columns: new[] { "provider", "service_sid", "recipient" },
            unique: true,
            filter: "lifted_utc IS NULL");

        migrationBuilder.CreateIndex(
            name: "suppressions_recipient",
            schema: "sms",
            table: "suppressions",
            columns: new[] { "recipient", "created_utc" });

        migrationBuilder.CreateIndex(
            name: "transitions_status",
            schema: "sms",
            table: "transitions",
            columns: new[] { "attempt_id", "status" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "verifications_time",
            schema: "sms",
            table: "verifications",
            column: "created_utc");

        migrationBuilder.CreateIndex(
            name: "verifications_user_open",
            schema: "sms",
            table: "verifications",
            column: "user_id",
            unique: true,
            filter: "state = 'pending'");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "codes",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "consents",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "contacts",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "counters",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "installation",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "migrations",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "phones",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "receipts",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "reminders",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "suppressions",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "transitions",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "usage",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "verifications",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "attempts",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "dispatches",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "messages",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "conversations",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "assignments",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "participants",
            schema: "sms");

        migrationBuilder.DropTable(
            name: "lines",
            schema: "sms");
    }
}
