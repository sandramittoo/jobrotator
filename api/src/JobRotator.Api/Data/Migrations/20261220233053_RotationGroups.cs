using System;
using JobRotator.Api.Domain;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobRotator.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261220233053_RotationGroups : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:Enum:account_role", "admin,employer,member")
            .Annotation("Npgsql:Enum:buyout_status", "accepted,declined,offered,paid")
            .Annotation("Npgsql:Enum:category", "Administrative,Construction,Culinary,Customer Service,Finance,Healthcare,Hospitality,Tech")
            .Annotation("Npgsql:Enum:cover_reason", "Bereavement,Family care,Other,Parental leave,Sabbatical,Sick day,Vacation")
            .Annotation("Npgsql:Enum:credential_kind", "certificate,degree,diploma,licence")
            .Annotation("Npgsql:Enum:location", "Hamilton,Kitchener-Waterloo,London,Mississauga,Ottawa,Remote,Toronto")
            .Annotation("Npgsql:Enum:member_group", "fair-chance,senior,student,volunteer")
            .Annotation("Npgsql:Enum:member_hours", "either,full,part")
            .Annotation("Npgsql:Enum:member_status", "available,hired,paused,placed")
            .Annotation("Npgsql:Enum:membership_plan", "senior,standard,student,volunteer")
            .Annotation("Npgsql:Enum:opening_hours", "full,part")
            .Annotation("Npgsql:Enum:opening_status", "closed,filled,open,paused")
            .Annotation("Npgsql:Enum:origin", "posted,seed")
            .Annotation("Npgsql:Enum:pay_period", "day,hour,month,placement,shift,week,year")
            .Annotation("Npgsql:Enum:queue_state", "accepted,declined,expired,offered,skipped,waiting")
            .Annotation("Npgsql:Enum:work_kind", "contract,cover,permanent,temporary")
            .Annotation("Npgsql:Enum:workplace", "Hybrid,On-site,Remote")
            .OldAnnotation("Npgsql:Enum:account_role", "admin,employer,member")
            .OldAnnotation("Npgsql:Enum:buyout_status", "accepted,declined,offered,paid")
            .OldAnnotation("Npgsql:Enum:category", "Administrative,Construction,Culinary,Customer Service,Finance,Healthcare,Hospitality,Tech")
            .OldAnnotation("Npgsql:Enum:cover_reason", "Bereavement,Family care,Other,Parental leave,Sabbatical,Sick day,Vacation")
            .OldAnnotation("Npgsql:Enum:credential_kind", "certificate,degree,diploma,licence")
            .OldAnnotation("Npgsql:Enum:location", "Hamilton,Kitchener-Waterloo,London,Mississauga,Ottawa,Remote,Toronto")
            .OldAnnotation("Npgsql:Enum:member_group", "fair-chance,senior,student,volunteer")
            .OldAnnotation("Npgsql:Enum:member_hours", "either,full,part")
            .OldAnnotation("Npgsql:Enum:member_status", "available,hired,paused,placed")
            .OldAnnotation("Npgsql:Enum:membership_plan", "senior,standard,student,volunteer")
            .OldAnnotation("Npgsql:Enum:opening_hours", "full,part")
            .OldAnnotation("Npgsql:Enum:opening_status", "closed,filled,open,paused")
            .OldAnnotation("Npgsql:Enum:origin", "posted,seed")
            .OldAnnotation("Npgsql:Enum:pay_period", "day,hour,month,placement,shift,week,year")
            .OldAnnotation("Npgsql:Enum:queue_state", "accepted,declined,expired,offered,waiting")
            .OldAnnotation("Npgsql:Enum:work_kind", "contract,cover,permanent,temporary")
            .OldAnnotation("Npgsql:Enum:workplace", "Hybrid,On-site,Remote");

        migrationBuilder.AddColumn<DateOnly>(
            name: "stint_end",
            table: "queue_entries",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "stint_reminded_at",
            table: "queue_entries",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "stint_start",
            table: "queue_entries",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "group_size",
            table: "openings",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "niche",
            table: "openings",
            type: "character varying(60)",
            maxLength: 60,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "open_to_anyone",
            table: "openings",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "stint_weeks",
            table: "openings",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "niches",
            columns: table => new
            {
                field = table.Column<Category>(type: "category", nullable: false),
                name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_niches", x => new { x.field, x.name });
            });

        migrationBuilder.CreateTable(
            name: "passes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                opening_id = table.Column<Guid>(type: "uuid", nullable: false),
                employer_id = table.Column<Guid>(type: "uuid", nullable: false),
                member_id = table.Column<Guid>(type: "uuid", nullable: false),
                reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_passes", x => x.id);
                table.ForeignKey(
                    name: "fk_passes_employers_employer_id",
                    column: x => x.employer_id,
                    principalTable: "employers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_passes_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_passes_openings_opening_id",
                    column: x => x.opening_id,
                    principalTable: "openings",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "role_applications",
            columns: table => new
            {
                opening_id = table.Column<Guid>(type: "uuid", nullable: false),
                member_id = table.Column<Guid>(type: "uuid", nullable: false),
                applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_role_applications", x => new { x.opening_id, x.member_id });
                table.ForeignKey(
                    name: "fk_role_applications_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_role_applications_openings_opening_id",
                    column: x => x.opening_id,
                    principalTable: "openings",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.AddCheckConstraint(
            name: "ck_openings_match",
            table: "openings",
            sql: "niche IS NULL OR NOT open_to_anyone");

        migrationBuilder.AddCheckConstraint(
            name: "ck_openings_rotation",
            table: "openings",
            sql: "(group_size IS NULL AND stint_weeks IS NULL) OR (group_size BETWEEN 5 AND 7 AND stint_weeks BETWEEN 2 AND 13 AND spots = 1)");

        migrationBuilder.CreateIndex(
            name: "ix_passes_at",
            table: "passes",
            column: "at");

        migrationBuilder.CreateIndex(
            name: "ix_passes_employer_id",
            table: "passes",
            column: "employer_id");

        migrationBuilder.CreateIndex(
            name: "ix_passes_member_id",
            table: "passes",
            column: "member_id");

        migrationBuilder.CreateIndex(
            name: "ix_passes_opening_id",
            table: "passes",
            column: "opening_id");

        migrationBuilder.CreateIndex(
            name: "ix_role_applications_member_id",
            table: "role_applications",
            column: "member_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "niches");

        migrationBuilder.DropTable(
            name: "passes");

        migrationBuilder.DropTable(
            name: "role_applications");

        migrationBuilder.DropCheckConstraint(
            name: "ck_openings_match",
            table: "openings");

        migrationBuilder.DropCheckConstraint(
            name: "ck_openings_rotation",
            table: "openings");

        migrationBuilder.DropColumn(
            name: "stint_end",
            table: "queue_entries");

        migrationBuilder.DropColumn(
            name: "stint_reminded_at",
            table: "queue_entries");

        migrationBuilder.DropColumn(
            name: "stint_start",
            table: "queue_entries");

        migrationBuilder.DropColumn(
            name: "group_size",
            table: "openings");

        migrationBuilder.DropColumn(
            name: "niche",
            table: "openings");

        migrationBuilder.DropColumn(
            name: "open_to_anyone",
            table: "openings");

        migrationBuilder.DropColumn(
            name: "stint_weeks",
            table: "openings");

        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:Enum:account_role", "admin,employer,member")
            .Annotation("Npgsql:Enum:buyout_status", "accepted,declined,offered,paid")
            .Annotation("Npgsql:Enum:category", "Administrative,Construction,Culinary,Customer Service,Finance,Healthcare,Hospitality,Tech")
            .Annotation("Npgsql:Enum:cover_reason", "Bereavement,Family care,Other,Parental leave,Sabbatical,Sick day,Vacation")
            .Annotation("Npgsql:Enum:credential_kind", "certificate,degree,diploma,licence")
            .Annotation("Npgsql:Enum:location", "Hamilton,Kitchener-Waterloo,London,Mississauga,Ottawa,Remote,Toronto")
            .Annotation("Npgsql:Enum:member_group", "fair-chance,senior,student,volunteer")
            .Annotation("Npgsql:Enum:member_hours", "either,full,part")
            .Annotation("Npgsql:Enum:member_status", "available,hired,paused,placed")
            .Annotation("Npgsql:Enum:membership_plan", "senior,standard,student,volunteer")
            .Annotation("Npgsql:Enum:opening_hours", "full,part")
            .Annotation("Npgsql:Enum:opening_status", "closed,filled,open,paused")
            .Annotation("Npgsql:Enum:origin", "posted,seed")
            .Annotation("Npgsql:Enum:pay_period", "day,hour,month,placement,shift,week,year")
            .Annotation("Npgsql:Enum:queue_state", "accepted,declined,expired,offered,waiting")
            .Annotation("Npgsql:Enum:work_kind", "contract,cover,permanent,temporary")
            .Annotation("Npgsql:Enum:workplace", "Hybrid,On-site,Remote")
            .OldAnnotation("Npgsql:Enum:account_role", "admin,employer,member")
            .OldAnnotation("Npgsql:Enum:buyout_status", "accepted,declined,offered,paid")
            .OldAnnotation("Npgsql:Enum:category", "Administrative,Construction,Culinary,Customer Service,Finance,Healthcare,Hospitality,Tech")
            .OldAnnotation("Npgsql:Enum:cover_reason", "Bereavement,Family care,Other,Parental leave,Sabbatical,Sick day,Vacation")
            .OldAnnotation("Npgsql:Enum:credential_kind", "certificate,degree,diploma,licence")
            .OldAnnotation("Npgsql:Enum:location", "Hamilton,Kitchener-Waterloo,London,Mississauga,Ottawa,Remote,Toronto")
            .OldAnnotation("Npgsql:Enum:member_group", "fair-chance,senior,student,volunteer")
            .OldAnnotation("Npgsql:Enum:member_hours", "either,full,part")
            .OldAnnotation("Npgsql:Enum:member_status", "available,hired,paused,placed")
            .OldAnnotation("Npgsql:Enum:membership_plan", "senior,standard,student,volunteer")
            .OldAnnotation("Npgsql:Enum:opening_hours", "full,part")
            .OldAnnotation("Npgsql:Enum:opening_status", "closed,filled,open,paused")
            .OldAnnotation("Npgsql:Enum:origin", "posted,seed")
            .OldAnnotation("Npgsql:Enum:pay_period", "day,hour,month,placement,shift,week,year")
            .OldAnnotation("Npgsql:Enum:queue_state", "accepted,declined,expired,offered,skipped,waiting")
            .OldAnnotation("Npgsql:Enum:work_kind", "contract,cover,permanent,temporary")
            .OldAnnotation("Npgsql:Enum:workplace", "Hybrid,On-site,Remote");
    }
}
