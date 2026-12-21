using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Planning.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261221200904_SyncEngine : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "push_truncated",
            schema: "planning",
            table: "tasks",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "push_truncated",
            schema: "planning",
            table: "events",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "sync_channels",
            schema: "planning",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                value = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("sync_cursors_pkey", x => new { x.user_id, x.name });
            });

        migrationBuilder.CreateTable(
            name: "sync_queue",
            schema: "planning",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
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
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "sync_channels",
            schema: "planning");

        migrationBuilder.DropTable(
            name: "sync_cursors",
            schema: "planning");

        migrationBuilder.DropTable(
            name: "sync_queue",
            schema: "planning");

        migrationBuilder.DropColumn(
            name: "push_truncated",
            schema: "planning",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "push_truncated",
            schema: "planning",
            table: "events");
    }
}
