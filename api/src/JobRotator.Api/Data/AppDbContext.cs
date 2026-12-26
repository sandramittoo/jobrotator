using JobRotator.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobRotator.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AccountEntity> Accounts => Set<AccountEntity>();
    public DbSet<UserEntity> Users => Set<UserEntity>();
    public DbSet<MemberEntity> Members => Set<MemberEntity>();
    public DbSet<MemberSkillEntity> MemberSkills => Set<MemberSkillEntity>();
    public DbSet<AgreementEntity> Agreements => Set<AgreementEntity>();
    public DbSet<AgreementSignatureEntity> AgreementSignatures => Set<AgreementSignatureEntity>();
    public DbSet<CredentialEntity> Credentials => Set<CredentialEntity>();
    public DbSet<PlacementEntity> Placements => Set<PlacementEntity>();
    public DbSet<EmployerEntity> Employers => Set<EmployerEntity>();
    public DbSet<OpeningEntity> Openings => Set<OpeningEntity>();
    public DbSet<QueueEntryEntity> QueueEntries => Set<QueueEntryEntity>();
    public DbSet<RoleApplicationEntity> RoleApplications => Set<RoleApplicationEntity>();
    public DbSet<LineDecisionEntity> LineDecisions => Set<LineDecisionEntity>();
    public DbSet<PassEntity> Passes => Set<PassEntity>();
    public DbSet<NicheEntity> Niches => Set<NicheEntity>();
    public DbSet<BuyoutEntity> Buyouts => Set<BuyoutEntity>();
    public DbSet<SubscriptionEntity> Subscriptions => Set<SubscriptionEntity>();
    public DbSet<PaymentEntity> Payments => Set<PaymentEntity>();
    public DbSet<SubmissionEntity> Submissions => Set<SubmissionEntity>();
    public DbSet<ApplicationEntity> Applications => Set<ApplicationEntity>();
    public DbSet<AuditLogEntity> AuditLog => Set<AuditLogEntity>();
    public DbSet<StripeEventEntity> StripeEvents => Set<StripeEventEntity>();

    protected override void OnModelCreating(ModelBuilder m)
    {
        m.Entity<AccountEntity>(e =>
        {
            e.ToTable("accounts", t => t.HasCheckConstraint("ck_accounts_one_profile",
                "role = 'admin' OR (member_id IS NULL) <> (employer_id IS NULL)"));
            e.HasKey(x => x.ClerkUserId);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            e.HasOne<MemberEntity>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<EmployerEntity>().WithMany().HasForeignKey(x => x.EmployerId).OnDelete(DeleteBehavior.Cascade);
            // One sign-in per profile.
            e.HasIndex(x => x.MemberId).IsUnique();
            e.HasIndex(x => x.EmployerId).IsUnique();
        });

        m.Entity<UserEntity>(e =>
        {
            e.ToTable("users");
            e.HasKey(x => x.ClerkUserId);
            e.HasIndex(x => x.SignedUpAt);
        });

        m.Entity<MemberEntity>(e =>
        {
            e.ToTable("members");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            // Unique on lower(email) is a functional index EF cannot model; the Init migration creates it.
            // One confirmed phone number per member: the check against one person holding several accounts.
            e.Property(x => x.BuiltResume).HasColumnType("jsonb");
            e.HasIndex(x => x.PhoneE164).IsUnique().HasFilter("phone_e164 IS NOT NULL");
            e.HasIndex(x => x.CardToken).IsUnique().HasFilter("card_token IS NOT NULL");
            e.Property(x => x.AgreementName).HasMaxLength(80);
            e.Property(x => x.AgreementIp).HasMaxLength(64);
            e.Property(x => x.AgreementUserAgent).HasMaxLength(300);
            e.Property(x => x.PhoneE164).HasMaxLength(16);
            e.Property(x => x.CardToken).HasMaxLength(32);
            // A signature always points at a version that exists, and a signed version can never be deleted.
            e.HasOne<AgreementEntity>().WithMany().HasForeignKey(x => x.AgreementVersion).OnDelete(DeleteBehavior.Restrict);
        });

        m.Entity<AgreementEntity>(e =>
        {
            e.ToTable("agreements");
            e.HasKey(x => x.Version);
            e.Property(x => x.Version).ValueGeneratedNever();
            e.Property(x => x.Title).HasMaxLength(120);
        });

        m.Entity<AgreementSignatureEntity>(e =>
        {
            e.ToTable("agreement_signatures");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => x.MemberId);
            e.Property(x => x.SignedName).HasMaxLength(80);
            e.Property(x => x.Ip).HasMaxLength(64);
            e.Property(x => x.UserAgent).HasMaxLength(300);
            // Deleting a member (they asked, or Clerk deleted the user) deletes their signatures with them.
            e.HasOne<MemberEntity>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AgreementEntity>().WithMany().HasForeignKey(x => x.Version).OnDelete(DeleteBehavior.Restrict);
        });

        m.Entity<MemberSkillEntity>(e =>
        {
            e.ToTable("member_skills", t => t.HasCheckConstraint("ck_member_skills_rank", "rank BETWEEN 0 AND 2"));
            e.HasKey(x => new { x.MemberId, x.Rank });
            e.HasOne<MemberEntity>().WithMany(x => x.Skills).HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
        });

        m.Entity<CredentialEntity>(e =>
        {
            e.ToTable("credentials");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasOne<MemberEntity>().WithMany(x => x.Credentials).HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
        });

        m.Entity<PlacementEntity>(e =>
        {
            e.ToTable("placements");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasOne<MemberEntity>().WithMany(x => x.Placements).HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<OpeningEntity>().WithMany().HasForeignKey(x => x.OpeningId).OnDelete(DeleteBehavior.SetNull);
        });

        m.Entity<EmployerEntity>(e =>
        {
            e.ToTable("employers");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
        });

        m.Entity<OpeningEntity>(e =>
        {
            e.ToTable("openings", t =>
            {
                t.HasCheckConstraint("ck_openings_spots", "spots >= 1");
                // A rotation role has both, within the plan's limits, and takes one person at a time; a one-off line has neither.
                t.HasCheckConstraint("ck_openings_rotation",
                    "(group_size IS NULL AND stint_weeks IS NULL) OR (group_size BETWEEN 5 AND 7 AND stint_weeks BETWEEN 2 AND 13 AND spots = 1)");
                t.HasCheckConstraint("ck_openings_match", "niche IS NULL OR NOT open_to_anyone");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Niche).HasMaxLength(60);
            e.HasOne<EmployerEntity>().WithMany().HasForeignKey(x => x.EmployerId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.Status);
        });

        m.Entity<RoleApplicationEntity>(e =>
        {
            e.ToTable("role_applications");
            e.HasKey(x => new { x.OpeningId, x.MemberId });
            e.HasOne<OpeningEntity>().WithMany(x => x.Applications).HasForeignKey(x => x.OpeningId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<MemberEntity>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.MemberId);
        });

        m.Entity<LineDecisionEntity>(e =>
        {
            e.ToTable("line_decisions");
            e.HasKey(x => new { x.OpeningId, x.MemberId });
            e.HasOne<OpeningEntity>().WithMany(x => x.Decisions).HasForeignKey(x => x.OpeningId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<MemberEntity>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.MemberId);
        });

        m.Entity<PassEntity>(e =>
        {
            e.ToTable("passes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Reason).HasMaxLength(500);
            e.HasOne<OpeningEntity>().WithMany().HasForeignKey(x => x.OpeningId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<EmployerEntity>().WithMany().HasForeignKey(x => x.EmployerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<MemberEntity>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.At);
        });

        m.Entity<NicheEntity>(e =>
        {
            e.ToTable("niches");
            e.HasKey(x => new { x.Field, x.Name });
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        });

        m.Entity<QueueEntryEntity>(e =>
        {
            e.ToTable("queue_entries");
            e.HasKey(x => new { x.OpeningId, x.MemberId });
            e.HasOne<OpeningEntity>().WithMany(x => x.QueueEntries).HasForeignKey(x => x.OpeningId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<MemberEntity>().WithMany(x => x.QueueEntries).HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.MemberId, x.State });
            e.HasIndex(x => new { x.State, x.RespondBy });
        });

        m.Entity<BuyoutEntity>(e =>
        {
            e.ToTable("buyouts", t => t.HasCheckConstraint("ck_buyouts_amount", "amount_cents > 0"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasOne<MemberEntity>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<EmployerEntity>().WithMany().HasForeignKey(x => x.EmployerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<OpeningEntity>().WithMany().HasForeignKey(x => x.OpeningId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.MemberId);
            e.HasIndex(x => x.EmployerId);
            // One live (not declined) buyout per employer and member, whatever two requests race.
            e.HasIndex(x => new { x.MemberId, x.EmployerId }).IsUnique().HasDatabaseName("ux_buyouts_live_pair").HasFilter("status <> 'declined'");
        });

        m.Entity<SubscriptionEntity>(e =>
        {
            e.ToTable("subscriptions");
            e.HasKey(x => x.MemberId);
            e.HasOne<MemberEntity>().WithOne().HasForeignKey<SubscriptionEntity>(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
        });

        m.Entity<PaymentEntity>(e =>
        {
            e.ToTable("payments", t => t.HasCheckConstraint("ck_payments_kind", "kind IN ('advert', 'membership', 'buyout')"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasOne<EmployerEntity>().WithMany().HasForeignKey(x => x.EmployerId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<MemberEntity>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.SetNull);
            // The Stripe webhook looks payments up by session and must find exactly one.
            e.HasIndex(x => x.StripeSessionId).IsUnique();
        });

        m.Entity<SubmissionEntity>(e =>
        {
            e.ToTable("submissions", t => t.HasCheckConstraint("ck_submissions_kind",
                "kind IN ('contact', 'sponsor', 'startup', 'talent', 'subscribe', 'apply')"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Payload).HasColumnType("jsonb");
        });

        m.Entity<ApplicationEntity>(e =>
        {
            e.ToTable("applications");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.BuiltCv).HasColumnType("jsonb");
            // An employer lists the applications to one of its openings.
            e.HasIndex(x => x.JobId);
        });

        m.Entity<AuditLogEntity>(e =>
        {
            e.ToTable("audit_log");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.At).HasDefaultValueSql("now()");
        });

        m.Entity<StripeEventEntity>(e =>
        {
            e.ToTable("stripe_events");
            e.HasKey(x => x.Id);
            e.Property(x => x.ReceivedAt).HasDefaultValueSql("now()");
        });
    }
}
