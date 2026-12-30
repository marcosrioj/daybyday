using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Messages.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229183333_ConversationLinks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "links",
            schema: "sms",
            columns: table => new
            {
                conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                item_kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                item_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("links_pkey", x => new { x.conversation_id, x.item_kind, x.item_id });
                table.CheckConstraint("links_item_kind", "item_kind IN ('task', 'event')");
                table.ForeignKey(
                    name: "links_conversation_fkey",
                    column: x => x.conversation_id,
                    principalSchema: "sms",
                    principalTable: "conversations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "links_item",
            schema: "sms",
            table: "links",
            columns: new[] { "user_id", "item_kind", "item_id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "links",
            schema: "sms");
    }
}
