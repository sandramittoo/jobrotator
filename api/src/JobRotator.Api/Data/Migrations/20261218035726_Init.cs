using System;
using JobRotator.Api.Domain;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobRotator.Api.Data.Migrations;

/// <inheritdoc />
public partial class Init : Migration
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
            .Annotation("Npgsql:Enum:queue_state", "accepted,declined,expired,offered,waiting")
            .Annotation("Npgsql:Enum:work_kind", "contract,cover,permanent,temporary")
            .Annotation("Npgsql:Enum:workplace", "Hybrid,On-site,Remote");

        migrationBuilder.CreateTable(
            name: "applications",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                job_id = table.Column<string>(type: "text", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                email = table.Column<string>(type: "text", nullable: false),
                phone = table.Column<string>(type: "text", nullable: false),
                cover_note = table.Column<string>(type: "text", nullable: false),
                cv_key = table.Column<string>(type: "text", nullable: true),
                built_cv = table.Column<string>(type: "jsonb", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_applications", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "audit_log",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                actor_clerk_id = table.Column<string>(type: "text", nullable: false),
                action = table.Column<string>(type: "text", nullable: false),
                target = table.Column<string>(type: "text", nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audit_log", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "employers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                contact = table.Column<string>(type: "text", nullable: false),
                email = table.Column<string>(type: "text", nullable: false),
                location = table.Column<Location>(type: "location", nullable: false),
                joined = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_employers", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "members",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                email = table.Column<string>(type: "text", nullable: false),
                phone = table.Column<string>(type: "text", nullable: false),
                location = table.Column<Location>(type: "location", nullable: false),
                any_location = table.Column<bool>(type: "boolean", nullable: false),
                headline = table.Column<string>(type: "text", nullable: false),
                about = table.Column<string>(type: "text", nullable: false),
                kinds = table.Column<WorkKind[]>(type: "work_kind[]", nullable: false),
                hours = table.Column<Hours>(type: "member_hours", nullable: false),
                available_from = table.Column<DateOnly>(type: "date", nullable: false),
                groups = table.Column<Group[]>(type: "member_group[]", nullable: false),
                referred_by = table.Column<string>(type: "text", nullable: false),
                plan = table.Column<MembershipId>(type: "membership_plan", nullable: false),
                status = table.Column<MemberStatus>(type: "member_status", nullable: false),
                joined = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_placed = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_members", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "stripe_events",
            columns: table => new
            {
                id = table.Column<string>(type: "text", nullable: false),
                received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stripe_events", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "submissions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "text", nullable: false),
                payload = table.Column<string>(type: "jsonb", nullable: false),
                file_key = table.Column<string>(type: "text", nullable: true),
                email_sent = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_submissions", x => x.id);
                table.CheckConstraint("ck_submissions_kind", "kind IN ('contact', 'sponsor', 'startup', 'talent', 'subscribe', 'apply')");
            });

        migrationBuilder.CreateTable(
            name: "openings",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                employer_id = table.Column<Guid>(type: "uuid", nullable: false),
                title = table.Column<string>(type: "text", nullable: false),
                field = table.Column<Category>(type: "category", nullable: false),
                kind = table.Column<WorkKind>(type: "work_kind", nullable: false),
                cover_reason = table.Column<CoverReason>(type: "cover_reason", nullable: true),
                location = table.Column<Location>(type: "location", nullable: false),
                workplace = table.Column<Workplace>(type: "workplace", nullable: false),
                hours = table.Column<OpeningHours>(type: "opening_hours", nullable: false),
                start = table.Column<DateOnly>(type: "date", nullable: false),
                end = table.Column<DateOnly>(type: "date", nullable: true),
                pay_amount = table.Column<long>(type: "bigint", nullable: true),
                pay_period = table.Column<PayPeriod>(type: "pay_period", nullable: true),
                summary = table.Column<string>(type: "text", nullable: false),
                requirements = table.Column<string[]>(type: "text[]", nullable: false),
                required_credentials = table.Column<string[]>(type: "text[]", nullable: false),
                spots = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<OpeningStatus>(type: "opening_status", nullable: false),
                posted = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                origin = table.Column<Origin>(type: "origin", nullable: false),
                featured_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_openings", x => x.id);
                table.CheckConstraint("ck_openings_spots", "spots >= 1");
                table.ForeignKey(
                    name: "fk_openings_employers_employer_id",
                    column: x => x.employer_id,
                    principalTable: "employers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "accounts",
            columns: table => new
            {
                clerk_user_id = table.Column<string>(type: "text", nullable: false),
                role = table.Column<Role>(type: "account_role", nullable: false),
                member_id = table.Column<Guid>(type: "uuid", nullable: true),
                employer_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_accounts", x => x.clerk_user_id);
                table.CheckConstraint("ck_accounts_one_profile", "role = 'admin' OR (member_id IS NULL) <> (employer_id IS NULL)");
                table.ForeignKey(
                    name: "fk_accounts_employers_employer_id",
                    column: x => x.employer_id,
                    principalTable: "employers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_accounts_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "credentials",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                member_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<CredentialKind>(type: "credential_kind", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                issuer = table.Column<string>(type: "text", nullable: false),
                year = table.Column<string>(type: "text", nullable: false),
                expires = table.Column<DateOnly>(type: "date", nullable: true),
                verified = table.Column<bool>(type: "boolean", nullable: false),
                proof_key = table.Column<string>(type: "text", nullable: true),
                proof_name = table.Column<string>(type: "text", nullable: true),
                proof_type = table.Column<string>(type: "text", nullable: true),
                proof_size = table.Column<long>(type: "bigint", nullable: true),
                uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_credentials", x => x.id);
                table.ForeignKey(
                    name: "fk_credentials_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "member_skills",
            columns: table => new
            {
                member_id = table.Column<Guid>(type: "uuid", nullable: false),
                rank = table.Column<int>(type: "integer", nullable: false),
                field = table.Column<Category>(type: "category", nullable: false),
                title = table.Column<string>(type: "text", nullable: false),
                years = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_member_skills", x => new { x.member_id, x.rank });
                table.CheckConstraint("ck_member_skills_rank", "rank BETWEEN 0 AND 2");
                table.ForeignKey(
                    name: "fk_member_skills_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "payments",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "text", nullable: false),
                stripe_session_id = table.Column<string>(type: "text", nullable: false),
                amount_cents = table.Column<long>(type: "bigint", nullable: false),
                currency = table.Column<string>(type: "text", nullable: false),
                status = table.Column<string>(type: "text", nullable: false),
                employer_id = table.Column<Guid>(type: "uuid", nullable: true),
                member_id = table.Column<Guid>(type: "uuid", nullable: true),
                plan_id = table.Column<string>(type: "text", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_payments", x => x.id);
                table.CheckConstraint("ck_payments_kind", "kind IN ('advert', 'membership')");
                table.ForeignKey(
                    name: "fk_payments_employers_employer_id",
                    column: x => x.employer_id,
                    principalTable: "employers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_payments_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "subscriptions",
            columns: table => new
            {
                member_id = table.Column<Guid>(type: "uuid", nullable: false),
                plan = table.Column<MembershipId>(type: "membership_plan", nullable: false),
                stripe_customer_id = table.Column<string>(type: "text", nullable: true),
                stripe_subscription_id = table.Column<string>(type: "text", nullable: true),
                status = table.Column<string>(type: "text", nullable: false),
                current_period_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_subscriptions", x => x.member_id);
                table.ForeignKey(
                    name: "fk_subscriptions_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "buyouts",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                member_id = table.Column<Guid>(type: "uuid", nullable: false),
                employer_id = table.Column<Guid>(type: "uuid", nullable: false),
                opening_id = table.Column<Guid>(type: "uuid", nullable: true),
                role = table.Column<string>(type: "text", nullable: false),
                amount_cents = table.Column<long>(type: "bigint", nullable: false),
                message = table.Column<string>(type: "text", nullable: false),
                status = table.Column<BuyoutStatus>(type: "buyout_status", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                responded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                paid_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_buyouts", x => x.id);
                table.CheckConstraint("ck_buyouts_amount", "amount_cents > 0");
                table.ForeignKey(
                    name: "fk_buyouts_employers_employer_id",
                    column: x => x.employer_id,
                    principalTable: "employers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_buyouts_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_buyouts_openings_opening_id",
                    column: x => x.opening_id,
                    principalTable: "openings",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "placements",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                member_id = table.Column<Guid>(type: "uuid", nullable: false),
                opening_id = table.Column<Guid>(type: "uuid", nullable: true),
                title = table.Column<string>(type: "text", nullable: false),
                employer_name = table.Column<string>(type: "text", nullable: false),
                start = table.Column<DateOnly>(type: "date", nullable: false),
                end = table.Column<DateOnly>(type: "date", nullable: true),
                reference = table.Column<bool>(type: "boolean", nullable: false),
                hired = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_placements", x => x.id);
                table.ForeignKey(
                    name: "fk_placements_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_placements_openings_opening_id",
                    column: x => x.opening_id,
                    principalTable: "openings",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "queue_entries",
            columns: table => new
            {
                opening_id = table.Column<Guid>(type: "uuid", nullable: false),
                member_id = table.Column<Guid>(type: "uuid", nullable: false),
                tier = table.Column<int>(type: "integer", nullable: false),
                same_city = table.Column<bool>(type: "boolean", nullable: false),
                state = table.Column<QueueState>(type: "queue_state", nullable: false),
                offered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                respond_by = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                responded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                reminded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_queue_entries", x => new { x.opening_id, x.member_id });
                table.ForeignKey(
                    name: "fk_queue_entries_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_queue_entries_openings_opening_id",
                    column: x => x.opening_id,
                    principalTable: "openings",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        // Emails are unique ignoring case. A functional index is outside what EF models, so it lives here.
        migrationBuilder.Sql("CREATE UNIQUE INDEX ix_members_email_lower ON members (lower(email));");
        migrationBuilder.Sql("CREATE UNIQUE INDEX ix_employers_email_lower ON employers (lower(email));");

        migrationBuilder.CreateIndex(
            name: "ix_accounts_employer_id",
            table: "accounts",
            column: "employer_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_accounts_member_id",
            table: "accounts",
            column: "member_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_buyouts_employer_id",
            table: "buyouts",
            column: "employer_id");

        migrationBuilder.CreateIndex(
            name: "ix_buyouts_member_id",
            table: "buyouts",
            column: "member_id");

        migrationBuilder.CreateIndex(
            name: "ix_buyouts_opening_id",
            table: "buyouts",
            column: "opening_id");

        migrationBuilder.CreateIndex(
            name: "ix_credentials_member_id",
            table: "credentials",
            column: "member_id");

        migrationBuilder.CreateIndex(
            name: "ix_openings_employer_id",
            table: "openings",
            column: "employer_id");

        migrationBuilder.CreateIndex(
            name: "ix_openings_status",
            table: "openings",
            column: "status");

        migrationBuilder.CreateIndex(
            name: "ix_payments_employer_id",
            table: "payments",
            column: "employer_id");

        migrationBuilder.CreateIndex(
            name: "ix_payments_member_id",
            table: "payments",
            column: "member_id");

        migrationBuilder.CreateIndex(
            name: "ix_payments_stripe_session_id",
            table: "payments",
            column: "stripe_session_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_placements_member_id",
            table: "placements",
            column: "member_id");

        migrationBuilder.CreateIndex(
            name: "ix_placements_opening_id",
            table: "placements",
            column: "opening_id");

        migrationBuilder.CreateIndex(
            name: "ix_queue_entries_member_id_state",
            table: "queue_entries",
            columns: new[] { "member_id", "state" });

        migrationBuilder.CreateIndex(
            name: "ix_queue_entries_state_respond_by",
            table: "queue_entries",
            columns: new[] { "state", "respond_by" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "accounts");

        migrationBuilder.DropTable(
            name: "applications");

        migrationBuilder.DropTable(
            name: "audit_log");

        migrationBuilder.DropTable(
            name: "buyouts");

        migrationBuilder.DropTable(
            name: "credentials");

        migrationBuilder.DropTable(
            name: "member_skills");

        migrationBuilder.DropTable(
            name: "payments");

        migrationBuilder.DropTable(
            name: "placements");

        migrationBuilder.DropTable(
            name: "queue_entries");

        migrationBuilder.DropTable(
            name: "stripe_events");

        migrationBuilder.DropTable(
            name: "submissions");

        migrationBuilder.DropTable(
            name: "subscriptions");

        migrationBuilder.DropTable(
            name: "openings");

        migrationBuilder.DropTable(
            name: "members");

        migrationBuilder.DropTable(
            name: "employers");

        migrationBuilder.AlterDatabase()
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
    }
}
