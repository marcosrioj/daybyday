using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Planning.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261222055837_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "planning");

        migrationBuilder.CreateTable(
            name: "attachments",
            schema: "planning",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                owner_kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                content_type = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                size_bytes = table.Column<long>(type: "bigint", nullable: false),
                sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                storage_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("attachments_pkey", x => x.id);
                table.CheckConstraint("attachments_kind", "owner_kind IN ('task', 'event', 'question')");
            });

        migrationBuilder.CreateTable(
            name: "calendars",
            schema: "planning",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                title = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                zone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                is_primary = table.Column<bool>(type: "boolean", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                deleted_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                external_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                external_etag = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                sync_state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                last_synced_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("calendars_pkey", x => x.id);
                table.CheckConstraint("calendars_sync_state", "sync_state IN ('synced', 'pending_push', 'pending_pull', 'conflict', 'local_only')");
            });

        migrationBuilder.CreateTable(
            name: "migrations",
            schema: "planning",
            columns: table => new
            {
                version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("migrations_pkey", x => x.version);
            });

        migrationBuilder.CreateTable(
            name: "record_versions",
            schema: "planning",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                record_id = table.Column<Guid>(type: "uuid", nullable: false),
                record_version = table.Column<int>(type: "integer", nullable: false),
                operation = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                source = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                before_json = table.Column<string>(type: "jsonb", nullable: true),
                after_json = table.Column<string>(type: "jsonb", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                undone_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("record_versions_pkey", x => x.id);
                table.CheckConstraint("record_versions_kind", "kind IN ('task', 'event', 'question')");
            });

        migrationBuilder.CreateTable(
            name: "sync_channels",
            schema: "planning",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                resource_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                expires_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("sync_channels_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "sync_cursors",
            schema: "planning",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                value = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("sync_cursors_pkey", x => new { x.user_id, x.provider, x.name });
            });

        migrationBuilder.CreateTable(
            name: "sync_queue",
            schema: "planning",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                record_id = table.Column<Guid>(type: "uuid", nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_error = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                remote_json = table.Column<string>(type: "jsonb", nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("sync_queue_pkey", x => x.id);
                table.CheckConstraint("sync_queue_kind", "kind IN ('task', 'event', 'task_list')");
                table.CheckConstraint("sync_queue_state", "state IN ('queued', 'conflict')");
            });

        migrationBuilder.CreateTable(
            name: "task_lists",
            schema: "planning",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                title = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                deleted_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                external_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                external_etag = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                sync_state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                last_synced_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("task_lists_pkey", x => x.id);
                table.CheckConstraint("task_lists_sync_state", "sync_state IN ('synced', 'pending_push', 'pending_pull', 'conflict', 'local_only')");
            });

        migrationBuilder.CreateTable(
            name: "events",
            schema: "planning",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                calendar_id = table.Column<Guid>(type: "uuid", nullable: false),
                title = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                description = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                location = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                start_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                end_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                start_date = table.Column<DateOnly>(type: "date", nullable: true),
                end_date = table.Column<DateOnly>(type: "date", nullable: true),
                zone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                recurrence_rule = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                series_id = table.Column<Guid>(type: "uuid", nullable: true),
                original_start_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                original_start_date = table.Column<DateOnly>(type: "date", nullable: true),
                cancelled = table.Column<bool>(type: "boolean", nullable: false),
                visibility = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                transparency = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                color_id = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                reminder_mode = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                reminders_json = table.Column<string>(type: "jsonb", nullable: false),
                attendees_json = table.Column<string>(type: "jsonb", nullable: false),
                meeting_link = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                web_link = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                completed = table.Column<bool>(type: "boolean", nullable: false),
                read_only = table.Column<bool>(type: "boolean", nullable: false),
                source = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                deleted_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                external_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                external_etag = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                sync_state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                last_synced_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                push_truncated = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("events_pkey", x => x.id);
                table.CheckConstraint("events_schedule", "(start_utc IS NOT NULL AND end_utc IS NOT NULL AND start_date IS NULL AND end_date IS NULL) OR (start_utc IS NULL AND end_utc IS NULL AND start_date IS NOT NULL AND end_date IS NOT NULL)");
                table.CheckConstraint("events_sync_state", "sync_state IN ('synced', 'pending_push', 'pending_pull', 'conflict', 'local_only')");
                table.ForeignKey(
                    name: "events_calendar_fkey",
                    column: x => x.calendar_id,
                    principalSchema: "planning",
                    principalTable: "calendars",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "events_series_fkey",
                    column: x => x.series_id,
                    principalSchema: "planning",
                    principalTable: "events",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "tasks",
            schema: "planning",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                list_id = table.Column<Guid>(type: "uuid", nullable: false),
                parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                title = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                description = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                due_date = table.Column<DateOnly>(type: "date", nullable: true),
                deadline = table.Column<DateOnly>(type: "date", nullable: true),
                completed = table.Column<bool>(type: "boolean", nullable: false),
                completed_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                position = table.Column<long>(type: "bigint", nullable: false),
                priority = table.Column<short>(type: "smallint", nullable: false),
                estimate_minutes = table.Column<int>(type: "integer", nullable: true),
                reminders_json = table.Column<string>(type: "jsonb", nullable: false),
                recurrence_rule = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                read_only = table.Column<bool>(type: "boolean", nullable: false),
                links_json = table.Column<string>(type: "jsonb", nullable: false),
                web_link = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                source = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                deleted_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                external_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                external_etag = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                sync_state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                last_synced_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                push_truncated = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                description_folded = table.Column<string>(type: "text", nullable: true, computedColumnSql: "translate(description, 'áàâãäåāăąçćčďéèêëēęěíìîïīłñńňóòôõöøōőřśšťúùûüūůűýÿźżžÁÀÂÃÄÅĀĂĄÇĆČĎÉÈÊËĒĘĚÍÌÎÏĪŁÑŃŇÓÒÔÕÖØŌŐŘŚŠŤÚÙÛÜŪŮŰÝŸŹŻŽ', 'aaaaaaaaacccdeeeeeeeiiiiilnnnoooooooorsstuuuuuuuyyzzzaaaaaaaaacccdeeeeeeeiiiiilnnnoooooooorsstuuuuuuuyyzzz')", stored: true),
                title_folded = table.Column<string>(type: "text", nullable: true, computedColumnSql: "translate(title, 'áàâãäåāăąçćčďéèêëēęěíìîïīłñńňóòôõöøōőřśšťúùûüūůűýÿźżžÁÀÂÃÄÅĀĂĄÇĆČĎÉÈÊËĒĘĚÍÌÎÏĪŁÑŃŇÓÒÔÕÖØŌŐŘŚŠŤÚÙÛÜŪŮŰÝŸŹŻŽ', 'aaaaaaaaacccdeeeeeeeiiiiilnnnoooooooorsstuuuuuuuyyzzzaaaaaaaaacccdeeeeeeeiiiiilnnnoooooooorsstuuuuuuuyyzzz')", stored: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("tasks_pkey", x => x.id);
                table.CheckConstraint("tasks_priority", "priority BETWEEN 0 AND 3");
                table.CheckConstraint("tasks_sync_state", "sync_state IN ('synced', 'pending_push', 'pending_pull', 'conflict', 'local_only')");
                table.ForeignKey(
                    name: "tasks_list_fkey",
                    column: x => x.list_id,
                    principalSchema: "planning",
                    principalTable: "task_lists",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "tasks_parent_fkey",
                    column: x => x.parent_id,
                    principalSchema: "planning",
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "task_items",
            schema: "planning",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                task_id = table.Column<Guid>(type: "uuid", nullable: false),
                natural_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                @checked = table.Column<bool>(name: "checked", type: "boolean", nullable: false),
                checked_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                position = table.Column<int>(type: "integer", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("task_items_pkey", x => x.id);
                table.ForeignKey(
                    name: "task_items_task_fkey",
                    column: x => x.task_id,
                    principalSchema: "planning",
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            schema: "planning",
            table: "migrations",
            column: "version",
            value: 2);

        migrationBuilder.CreateIndex(
            name: "attachments_owner",
            schema: "planning",
            table: "attachments",
            columns: new[] { "user_id", "owner_kind", "owner_id" });

        migrationBuilder.CreateIndex(
            name: "calendars_external",
            schema: "planning",
            table: "calendars",
            columns: new[] { "user_id", "provider", "external_id" },
            unique: true,
            filter: "external_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "calendars_primary",
            schema: "planning",
            table: "calendars",
            column: "user_id",
            unique: true,
            filter: "is_primary AND deleted_utc IS NULL");

        migrationBuilder.CreateIndex(
            name: "events_external",
            schema: "planning",
            table: "events",
            columns: new[] { "user_id", "provider", "external_id" },
            unique: true,
            filter: "external_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "events_series",
            schema: "planning",
            table: "events",
            column: "series_id");

        migrationBuilder.CreateIndex(
            name: "events_start",
            schema: "planning",
            table: "events",
            columns: new[] { "user_id", "start_utc" });

        migrationBuilder.CreateIndex(
            name: "events_start_date",
            schema: "planning",
            table: "events",
            columns: new[] { "user_id", "start_date" });

        migrationBuilder.CreateIndex(
            name: "events_updated",
            schema: "planning",
            table: "events",
            columns: new[] { "user_id", "updated_utc", "id" });

        migrationBuilder.CreateIndex(
            name: "IX_events_calendar_id",
            schema: "planning",
            table: "events",
            column: "calendar_id");

        migrationBuilder.CreateIndex(
            name: "record_versions_operation",
            schema: "planning",
            table: "record_versions",
            column: "operation_id");

        migrationBuilder.CreateIndex(
            name: "record_versions_record",
            schema: "planning",
            table: "record_versions",
            columns: new[] { "user_id", "kind", "record_id", "record_version" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "record_versions_time",
            schema: "planning",
            table: "record_versions",
            columns: new[] { "user_id", "created_utc", "id" });

        migrationBuilder.CreateIndex(
            name: "sync_channels_expiry",
            schema: "planning",
            table: "sync_channels",
            columns: new[] { "user_id", "expires_utc" });

        migrationBuilder.CreateIndex(
            name: "sync_queue_due",
            schema: "planning",
            table: "sync_queue",
            columns: new[] { "user_id", "state", "next_attempt_utc" });

        migrationBuilder.CreateIndex(
            name: "sync_queue_record",
            schema: "planning",
            table: "sync_queue",
            columns: new[] { "user_id", "kind", "record_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "task_items_key",
            schema: "planning",
            table: "task_items",
            columns: new[] { "task_id", "natural_key" },
            unique: true,
            filter: "natural_key IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "task_items_order",
            schema: "planning",
            table: "task_items",
            columns: new[] { "task_id", "position" });

        migrationBuilder.CreateIndex(
            name: "task_lists_external",
            schema: "planning",
            table: "task_lists",
            columns: new[] { "user_id", "provider", "external_id" },
            unique: true,
            filter: "external_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "task_lists_order",
            schema: "planning",
            table: "task_lists",
            columns: new[] { "user_id", "position" });

        migrationBuilder.CreateIndex(
            name: "IX_tasks_list_id",
            schema: "planning",
            table: "tasks",
            column: "list_id");

        migrationBuilder.CreateIndex(
            name: "tasks_due",
            schema: "planning",
            table: "tasks",
            columns: new[] { "user_id", "due_date" });

        migrationBuilder.CreateIndex(
            name: "tasks_external",
            schema: "planning",
            table: "tasks",
            columns: new[] { "user_id", "provider", "external_id" },
            unique: true,
            filter: "external_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "tasks_order",
            schema: "planning",
            table: "tasks",
            columns: new[] { "user_id", "list_id", "position" });

        migrationBuilder.CreateIndex(
            name: "tasks_parent",
            schema: "planning",
            table: "tasks",
            column: "parent_id");

        migrationBuilder.CreateIndex(
            name: "tasks_updated",
            schema: "planning",
            table: "tasks",
            columns: new[] { "user_id", "updated_utc", "id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "attachments",
            schema: "planning");

        migrationBuilder.DropTable(
            name: "events",
            schema: "planning");

        migrationBuilder.DropTable(
            name: "migrations",
            schema: "planning");

        migrationBuilder.DropTable(
            name: "record_versions",
            schema: "planning");

        migrationBuilder.DropTable(
            name: "sync_channels",
            schema: "planning");

        migrationBuilder.DropTable(
            name: "sync_cursors",
            schema: "planning");

        migrationBuilder.DropTable(
            name: "sync_queue",
            schema: "planning");

        migrationBuilder.DropTable(
            name: "task_items",
            schema: "planning");

        migrationBuilder.DropTable(
            name: "calendars",
            schema: "planning");

        migrationBuilder.DropTable(
            name: "tasks",
            schema: "planning");

        migrationBuilder.DropTable(
            name: "task_lists",
            schema: "planning");
    }
}
