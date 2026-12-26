using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobRotator.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261226065717_WorkflowGaps : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "handled_at",
            table: "submissions",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "left_line",
            table: "queue_entries",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "sign_reminded_at",
            table: "members",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "expiry_reminded_at",
            table: "credentials",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "rejected_reason",
            table: "credentials",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "unpaid_reminded_at",
            table: "buyouts",
            type: "timestamp with time zone",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "handled_at",
            table: "submissions");

        migrationBuilder.DropColumn(
            name: "left_line",
            table: "queue_entries");

        migrationBuilder.DropColumn(
            name: "sign_reminded_at",
            table: "members");

        migrationBuilder.DropColumn(
            name: "expiry_reminded_at",
            table: "credentials");

        migrationBuilder.DropColumn(
            name: "rejected_reason",
            table: "credentials");

        migrationBuilder.DropColumn(
            name: "unpaid_reminded_at",
            table: "buyouts");
    }
}
