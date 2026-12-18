using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobRotator.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261218075606_LiveBuyoutPerPair : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "ux_buyouts_live_pair",
            table: "buyouts",
            columns: new[] { "member_id", "employer_id" },
            unique: true,
            filter: "status <> 'declined'");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ux_buyouts_live_pair",
            table: "buyouts");
    }
}
