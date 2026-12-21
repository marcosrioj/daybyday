using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Security.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261221204732_OAuthServer : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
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
                resource = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                expires_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("oauth_requests_pkey", x => x.id);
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

        migrationBuilder.CreateIndex(
            name: "oauth_audit_time",
            schema: "security",
            table: "oauth_audit",
            columns: new[] { "time_utc", "id" });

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
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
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
            name: "oauth_grants",
            schema: "security");
    }
}
