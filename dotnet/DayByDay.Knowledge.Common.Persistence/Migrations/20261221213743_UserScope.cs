using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DayByDay.Knowledge.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261221213743_UserScope : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "tags_name",
            schema: "knowledge",
            table: "tags");

        migrationBuilder.DropIndex(
            name: "questions_updated",
            schema: "knowledge",
            table: "questions");

        migrationBuilder.DropIndex(
            name: "question_versions_created",
            schema: "knowledge",
            table: "question_versions");

        migrationBuilder.DropIndex(
            name: "question_versions_question",
            schema: "knowledge",
            table: "question_versions");

        migrationBuilder.AddColumn<Guid>(
            name: "user_id",
            schema: "knowledge",
            table: "tags",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-4000-8000-0000000d4b01"));

        migrationBuilder.AddColumn<Guid>(
            name: "user_id",
            schema: "knowledge",
            table: "questions",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-4000-8000-0000000d4b01"));

        migrationBuilder.AddColumn<Guid>(
            name: "user_id",
            schema: "knowledge",
            table: "question_versions",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-4000-8000-0000000d4b01"));

        migrationBuilder.CreateIndex(
            name: "tags_name",
            schema: "knowledge",
            table: "tags",
            columns: new[] { "user_id", "name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "questions_updated",
            schema: "knowledge",
            table: "questions",
            columns: new[] { "user_id", "updated_utc", "id" });

        migrationBuilder.CreateIndex(
            name: "question_versions_created",
            schema: "knowledge",
            table: "question_versions",
            columns: new[] { "user_id", "created_utc" });

        migrationBuilder.CreateIndex(
            name: "question_versions_question",
            schema: "knowledge",
            table: "question_versions",
            columns: new[] { "user_id", "question_id", "created_utc" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "tags_name",
            schema: "knowledge",
            table: "tags");

        migrationBuilder.DropIndex(
            name: "questions_updated",
            schema: "knowledge",
            table: "questions");

        migrationBuilder.DropIndex(
            name: "question_versions_created",
            schema: "knowledge",
            table: "question_versions");

        migrationBuilder.DropIndex(
            name: "question_versions_question",
            schema: "knowledge",
            table: "question_versions");

        migrationBuilder.DropColumn(
            name: "user_id",
            schema: "knowledge",
            table: "tags");

        migrationBuilder.DropColumn(
            name: "user_id",
            schema: "knowledge",
            table: "questions");

        migrationBuilder.DropColumn(
            name: "user_id",
            schema: "knowledge",
            table: "question_versions");

        migrationBuilder.CreateIndex(
            name: "tags_name",
            schema: "knowledge",
            table: "tags",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "questions_updated",
            schema: "knowledge",
            table: "questions",
            columns: new[] { "updated_utc", "id" });

        migrationBuilder.CreateIndex(
            name: "question_versions_created",
            schema: "knowledge",
            table: "question_versions",
            column: "created_utc");

        migrationBuilder.CreateIndex(
            name: "question_versions_question",
            schema: "knowledge",
            table: "question_versions",
            columns: new[] { "question_id", "created_utc" });
    }
}
