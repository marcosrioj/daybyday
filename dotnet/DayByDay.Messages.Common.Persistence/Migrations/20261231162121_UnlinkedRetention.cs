using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Messages.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261231162121_UnlinkedRetention : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "unlinked_keep_days",
            schema: "messages",
            table: "preferences",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "reprocessed_sort_utc",
            schema: "messages",
            table: "messages",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "preferences_unlinked_keep_days",
            schema: "messages",
            table: "preferences",
            sql: "unlinked_keep_days IS NULL OR (channel = '' AND unlinked_keep_days BETWEEN 1 AND 1095)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "preferences_unlinked_keep_days",
            schema: "messages",
            table: "preferences");

        migrationBuilder.DropColumn(
            name: "unlinked_keep_days",
            schema: "messages",
            table: "preferences");

        migrationBuilder.DropColumn(
            name: "reprocessed_sort_utc",
            schema: "messages",
            table: "messages");
    }
}
