using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobRotator.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261223200722_GroupDecisionsAndResumes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "built_resume",
            table: "members",
            type: "jsonb",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "resume_key",
            table: "members",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "resume_name",
            table: "members",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "resume_size",
            table: "members",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "resume_uploaded_at",
            table: "members",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "line_decisions",
            columns: table => new
            {
                opening_id = table.Column<Guid>(type: "uuid", nullable: false),
                member_id = table.Column<Guid>(type: "uuid", nullable: false),
                accepted = table.Column<bool>(type: "boolean", nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_line_decisions", x => new { x.opening_id, x.member_id });
                table.ForeignKey(
                    name: "fk_line_decisions_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_line_decisions_openings_opening_id",
                    column: x => x.opening_id,
                    principalTable: "openings",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_applications_job_id",
            table: "applications",
            column: "job_id");

        migrationBuilder.CreateIndex(
            name: "ix_line_decisions_member_id",
            table: "line_decisions",
            column: "member_id");

        // Companies now accept people into a rotation group before anyone is offered a stint. Whoever a rotation role had
        // already offered one to counts as accepted, so groups that are running carry on; the rest wait for the company.
        migrationBuilder.Sql("""
            INSERT INTO line_decisions (opening_id, member_id, accepted, at)
            SELECT q.opening_id, q.member_id, true, COALESCE(q.offered_at, now())
            FROM queue_entries q JOIN openings o ON o.id = q.opening_id
            WHERE o.group_size IS NOT NULL AND q.state IN ('offered', 'accepted', 'declined', 'expired');
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "line_decisions");

        migrationBuilder.DropIndex(
            name: "ix_applications_job_id",
            table: "applications");

        migrationBuilder.DropColumn(
            name: "built_resume",
            table: "members");

        migrationBuilder.DropColumn(
            name: "resume_key",
            table: "members");

        migrationBuilder.DropColumn(
            name: "resume_name",
            table: "members");

        migrationBuilder.DropColumn(
            name: "resume_size",
            table: "members");

        migrationBuilder.DropColumn(
            name: "resume_uploaded_at",
            table: "members");
    }
}
