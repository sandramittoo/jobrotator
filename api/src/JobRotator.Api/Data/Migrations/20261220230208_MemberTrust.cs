using System;
using JobRotator.Api.Domain;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobRotator.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261220230208_MemberTrust : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "agreement_ip",
            table: "members",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "agreement_name",
            table: "members",
            type: "character varying(80)",
            maxLength: 80,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "agreement_signed_at",
            table: "members",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "agreement_user_agent",
            table: "members",
            type: "character varying(300)",
            maxLength: 300,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "agreement_version",
            table: "members",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "card_token",
            table: "members",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "phone_e164",
            table: "members",
            type: "character varying(16)",
            maxLength: 16,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "phone_verified_at",
            table: "members",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "agreements",
            columns: table => new
            {
                version = table.Column<int>(type: "integer", nullable: false),
                title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                body = table.Column<string>(type: "text", nullable: false),
                published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                published_by = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_agreements", x => x.version);
            });

        // Version 1 is the sample, so members can sign from the first day; staff publish the real text as version 2.
        migrationBuilder.InsertData(
            table: "agreements",
            columns: ["version", "title", "body", "published_at", "published_by"],
            values: new object[] { SampleAgreement.Version, SampleAgreement.Title, SampleAgreement.Body, new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero), "" });

        migrationBuilder.CreateTable(
            name: "agreement_signatures",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                member_id = table.Column<Guid>(type: "uuid", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                signed_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                signed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                user_agent = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_agreement_signatures", x => x.id);
                table.ForeignKey(
                    name: "fk_agreement_signatures_agreements_version",
                    column: x => x.version,
                    principalTable: "agreements",
                    principalColumn: "version",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_agreement_signatures_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_members_agreement_version",
            table: "members",
            column: "agreement_version");

        migrationBuilder.CreateIndex(
            name: "ix_members_card_token",
            table: "members",
            column: "card_token",
            unique: true,
            filter: "card_token IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_members_phone_e164",
            table: "members",
            column: "phone_e164",
            unique: true,
            filter: "phone_e164 IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_agreement_signatures_member_id",
            table: "agreement_signatures",
            column: "member_id");

        migrationBuilder.CreateIndex(
            name: "ix_agreement_signatures_version",
            table: "agreement_signatures",
            column: "version");

        migrationBuilder.AddForeignKey(
            name: "fk_members_agreements_agreement_version",
            table: "members",
            column: "agreement_version",
            principalTable: "agreements",
            principalColumn: "version",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_members_agreements_agreement_version",
            table: "members");

        migrationBuilder.DropTable(
            name: "agreement_signatures");

        migrationBuilder.DropTable(
            name: "agreements");

        migrationBuilder.DropIndex(
            name: "ix_members_agreement_version",
            table: "members");

        migrationBuilder.DropIndex(
            name: "ix_members_card_token",
            table: "members");

        migrationBuilder.DropIndex(
            name: "ix_members_phone_e164",
            table: "members");

        migrationBuilder.DropColumn(
            name: "agreement_ip",
            table: "members");

        migrationBuilder.DropColumn(
            name: "agreement_name",
            table: "members");

        migrationBuilder.DropColumn(
            name: "agreement_signed_at",
            table: "members");

        migrationBuilder.DropColumn(
            name: "agreement_user_agent",
            table: "members");

        migrationBuilder.DropColumn(
            name: "agreement_version",
            table: "members");

        migrationBuilder.DropColumn(
            name: "card_token",
            table: "members");

        migrationBuilder.DropColumn(
            name: "phone_e164",
            table: "members");

        migrationBuilder.DropColumn(
            name: "phone_verified_at",
            table: "members");
    }
}
