using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Planning.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218035609_IndexOutbox : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "outbox_item_id",
            schema: "planning",
            table: "outbox",
            column: "item_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "outbox_item_id",
            schema: "planning",
            table: "outbox");
    }
}
