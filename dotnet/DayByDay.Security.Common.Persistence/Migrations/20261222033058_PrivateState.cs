using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Security.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261222033058_PrivateState : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "openai_keys",
            schema: "security");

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

        migrationBuilder.CreateIndex(
            name: "mcp_idempotency_created_idx",
            schema: "security",
            table: "mcp_idempotency",
            column: "created_utc");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "mcp_idempotency",
            schema: "security");

        migrationBuilder.DropTable(
            name: "user_documents",
            schema: "security");

        migrationBuilder.CreateTable(
            name: "openai_keys",
            schema: "security",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                payload = table.Column<byte[]>(type: "bytea", maxLength: 8192, nullable: false),
                updated_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("openai_keys_pkey", x => x.user_id);
            });
    }
}
