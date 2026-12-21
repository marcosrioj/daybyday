using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Security.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261221213814_ActivityScope : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "activity_time",
            schema: "security",
            table: "activity");

        migrationBuilder.AddColumn<Guid>(
            name: "user_id",
            schema: "security",
            table: "activity",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-4000-8000-0000000d4b01"));

        migrationBuilder.CreateIndex(
            name: "activity_time",
            schema: "security",
            table: "activity",
            columns: new[] { "user_id", "started_utc", "id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "activity_time",
            schema: "security",
            table: "activity");

        migrationBuilder.DropColumn(
            name: "user_id",
            schema: "security",
            table: "activity");

        migrationBuilder.CreateIndex(
            name: "activity_time",
            schema: "security",
            table: "activity",
            columns: new[] { "started_utc", "id" });
    }
}
