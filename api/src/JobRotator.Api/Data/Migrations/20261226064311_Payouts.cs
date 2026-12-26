using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobRotator.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261226064311_Payouts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "payout_account_id",
            table: "members",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "transfer_id",
            table: "buyouts",
            type: "text",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "payout_account_id",
            table: "members");

        migrationBuilder.DropColumn(
            name: "transfer_id",
            table: "buyouts");
    }
}
