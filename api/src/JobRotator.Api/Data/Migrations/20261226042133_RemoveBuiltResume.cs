using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobRotator.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261226042133_RemoveBuiltResume : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "built_resume",
            table: "members");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "built_resume",
            table: "members",
            type: "jsonb",
            nullable: true);
    }
}
