using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Security.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261222055833_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "security");

        migrationBuilder.CreateTable(
            name: "activity",
            schema: "security",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                interaction_id = table.Column<Guid>(type: "uuid", nullable: true),
                source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                action = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                target = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                detail = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                outcome = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                changes_json = table.Column<string>(type: "text", nullable: true),
                started_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                finished_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("activity_pkey", x => x.id);
                table.ForeignKey(
                    name: "activity_interaction_fk",
                    column: x => x.interaction_id,
                    principalSchema: "security",
                    principalTable: "activity",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "integrations",
            schema: "security",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                subject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                payload = table.Column<byte[]>(type: "bytea", maxLength: 16384, nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("integrations_pkey", x => new { x.user_id, x.provider });
            });

        migrationBuilder.CreateTable(
            name: "mcp_idempotency",
            schema: "security",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                action = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                result = table.Column<string>(type: "text", nullable: true),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("mcp_idempotency_pkey", x => new { x.user_id, x.key });
                table.CheckConstraint("mcp_idempotency_size", "char_length(result) <= 1048576");
            });

        migrationBuilder.CreateTable(
            name: "migrations",
            schema: "security",
            columns: table => new
            {
                version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("migrations_pkey", x => x.version);
            });

        migrationBuilder.CreateTable(
            name: "oauth_audit",
            schema: "security",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                time_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                @event = table.Column<string>(name: "event", type: "character varying(32)", maxLength: 32, nullable: false),
                client_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                grant_id = table.Column<Guid>(type: "uuid", nullable: true),
                user_id = table.Column<Guid>(type: "uuid", nullable: true),
                detail = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("oauth_audit_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "oauth_clients",
            schema: "security",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                client_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                redirect_uris_json = table.Column<string>(type: "text", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_used_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("oauth_clients_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "oauth_grants",
            schema: "security",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                client_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                scopes = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                resource = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_used_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                revoked_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("oauth_grants_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "oauth_requests",
            schema: "security",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                client_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                redirect_uri = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                scopes = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                state = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                code_challenge = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                resource = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                expires_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("oauth_requests_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "user_documents",
            schema: "security",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                content = table.Column<string>(type: "text", nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("user_documents_pkey", x => new { x.user_id, x.name });
                table.CheckConstraint("user_documents_size", "char_length(content) <= 1048576");
            });

        migrationBuilder.CreateTable(
            name: "users",
            schema: "security",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                role = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_seen_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                disabled_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("users_pkey", x => x.id);
                table.CheckConstraint("users_role", "role IN ('admin', 'user')");
            });

        migrationBuilder.CreateTable(
            name: "variables",
            schema: "security",
            columns: table => new
            {
                name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                value = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("variables_pkey", x => x.name);
            });

        migrationBuilder.CreateTable(
            name: "oauth_codes",
            schema: "security",
            columns: table => new
            {
                code_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                grant_id = table.Column<Guid>(type: "uuid", nullable: false),
                client_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                redirect_uri = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                code_challenge = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                expires_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                used_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("oauth_codes_pkey", x => x.code_hash);
                table.ForeignKey(
                    name: "oauth_codes_grant_fk",
                    column: x => x.grant_id,
                    principalSchema: "security",
                    principalTable: "oauth_grants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "oauth_tokens",
            schema: "security",
            columns: table => new
            {
                token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                grant_id = table.Column<Guid>(type: "uuid", nullable: false),
                scopes = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                expires_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                used_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("oauth_tokens_pkey", x => x.token_hash);
                table.ForeignKey(
                    name: "oauth_tokens_grant_fk",
                    column: x => x.grant_id,
                    principalSchema: "security",
                    principalTable: "oauth_grants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "user_identities",
            schema: "security",
            columns: table => new
            {
                provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                subject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("user_identities_pkey", x => new { x.provider, x.subject });
                table.ForeignKey(
                    name: "user_identities_user_fkey",
                    column: x => x.user_id,
                    principalSchema: "security",
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            schema: "security",
            table: "migrations",
            column: "version",
            value: 2);

        migrationBuilder.CreateIndex(
            name: "activity_interaction",
            schema: "security",
            table: "activity",
            column: "interaction_id");

        migrationBuilder.CreateIndex(
            name: "activity_time",
            schema: "security",
            table: "activity",
            columns: new[] { "user_id", "started_utc", "id" });

        migrationBuilder.CreateIndex(
            name: "integrations_email",
            schema: "security",
            table: "integrations",
            columns: new[] { "provider", "email" });

        migrationBuilder.CreateIndex(
            name: "integrations_subject",
            schema: "security",
            table: "integrations",
            columns: new[] { "provider", "subject" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "mcp_idempotency_created_idx",
            schema: "security",
            table: "mcp_idempotency",
            column: "created_utc");

        migrationBuilder.CreateIndex(
            name: "oauth_audit_time",
            schema: "security",
            table: "oauth_audit",
            columns: new[] { "time_utc", "id" });

        migrationBuilder.CreateIndex(
            name: "oauth_audit_user",
            schema: "security",
            table: "oauth_audit",
            columns: new[] { "user_id", "time_utc", "id" });

        migrationBuilder.CreateIndex(
            name: "oauth_clients_client_id",
            schema: "security",
            table: "oauth_clients",
            column: "client_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "oauth_codes_grant",
            schema: "security",
            table: "oauth_codes",
            column: "grant_id");

        migrationBuilder.CreateIndex(
            name: "oauth_grants_user",
            schema: "security",
            table: "oauth_grants",
            columns: new[] { "user_id", "created_utc" });

        migrationBuilder.CreateIndex(
            name: "oauth_requests_expires",
            schema: "security",
            table: "oauth_requests",
            column: "expires_utc");

        migrationBuilder.CreateIndex(
            name: "oauth_tokens_expires",
            schema: "security",
            table: "oauth_tokens",
            column: "expires_utc");

        migrationBuilder.CreateIndex(
            name: "oauth_tokens_grant",
            schema: "security",
            table: "oauth_tokens",
            column: "grant_id");

        migrationBuilder.CreateIndex(
            name: "user_identities_user",
            schema: "security",
            table: "user_identities",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "users_email",
            schema: "security",
            table: "users",
            column: "email",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "activity",
            schema: "security");

        migrationBuilder.DropTable(
            name: "integrations",
            schema: "security");

        migrationBuilder.DropTable(
            name: "mcp_idempotency",
            schema: "security");

        migrationBuilder.DropTable(
            name: "migrations",
            schema: "security");

        migrationBuilder.DropTable(
            name: "oauth_audit",
            schema: "security");

        migrationBuilder.DropTable(
            name: "oauth_clients",
            schema: "security");

        migrationBuilder.DropTable(
            name: "oauth_codes",
            schema: "security");

        migrationBuilder.DropTable(
            name: "oauth_requests",
            schema: "security");

        migrationBuilder.DropTable(
            name: "oauth_tokens",
            schema: "security");

        migrationBuilder.DropTable(
            name: "user_documents",
            schema: "security");

        migrationBuilder.DropTable(
            name: "user_identities",
            schema: "security");

        migrationBuilder.DropTable(
            name: "variables",
            schema: "security");

        migrationBuilder.DropTable(
            name: "oauth_grants",
            schema: "security");

        migrationBuilder.DropTable(
            name: "users",
            schema: "security");
    }
}
