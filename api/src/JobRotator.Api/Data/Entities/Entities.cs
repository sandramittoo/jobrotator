using JobRotator.Api.Domain;

namespace JobRotator.Api.Data.Entities;

// Mutable classes for EF. The immutable records in Domain/ stay the shape the rotation rules and the API use;
// mapping between the two belongs to the engine and endpoints.

public class AccountEntity
{
    public string ClerkUserId { get; set; } = "";
    public Role Role { get; set; }
    public Guid? MemberId { get; set; }
    public Guid? EmployerId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Everyone who has signed up, from the moment Clerk creates their sign-in, whether or not they went on to make a profile.
/// A copy of what Clerk holds, kept so staff can see who is who in the database; nothing decides access from it.
/// </summary>
public class UserEntity
{
    public string ClerkUserId { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public DateTimeOffset SignedUpAt { get; set; }
    /// <summary>When Clerk last changed this person. An event older than this is ignored, since webhooks can arrive out of order.</summary>
    public DateTimeOffset UpdatedAt { get; set; }
}

public class MemberEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public Location Location { get; set; }
    public bool AnyLocation { get; set; }
    public string Headline { get; set; } = "";
    public string About { get; set; } = "";
    public WorkKind[] Kinds { get; set; } = [];
    public Hours Hours { get; set; }
    public DateOnly AvailableFrom { get; set; }
    public Group[] Groups { get; set; } = [];
    public string ReferredBy { get; set; } = "";
    public MembershipId Plan { get; set; }
    public MemberStatus Status { get; set; }
    public DateTimeOffset Joined { get; set; }
    public DateTimeOffset? LastPlaced { get; set; }

    /// <summary>The agreement version signed, the name typed as the signature, and when. All null until the member signs.</summary>
    public int? AgreementVersion { get; set; }
    public string? AgreementName { get; set; }
    public DateTimeOffset? AgreementSignedAt { get; set; }
    /// <summary>Where the signature came from, kept as evidence for staff. Never sent to the site.</summary>
    public string? AgreementIp { get; set; }
    public string? AgreementUserAgent { get; set; }

    /// <summary>The number Clerk confirmed by text message, in E.164. Unique, so one person cannot hold two accounts.</summary>
    public string? PhoneE164 { get; set; }
    public DateTimeOffset? PhoneVerifiedAt { get; set; }

    /// <summary>
    /// The member's resume, a stored file. Companies open it from a line this member is in.
    /// </summary>
    public string? ResumeKey { get; set; }
    public string? ResumeName { get; set; }
    public long? ResumeSize { get; set; }
    public DateTimeOffset? ResumeUploadedAt { get; set; }

    /// <summary>The Stripe account their buyout is paid into. Stripe holds the bank details; only its id is kept here.</summary>
    public string? PayoutAccountId { get; set; }

    /// <summary>Whether anyone who scans the member's card can open the resume. The member decides.</summary>
    public bool ResumeOnCard { get; set; }

    /// <summary>The random code in the member's QR card link. Unique; the member can swap it for a new one.</summary>
    public string? CardToken { get; set; }

    /// <summary>When they were asked to sign the agreement by email. Cleared when a new version has to be signed.</summary>
    public DateTimeOffset? SignRemindedAt { get; set; }

    public List<MemberSkillEntity> Skills { get; set; } = [];
    public List<CredentialEntity> Credentials { get; set; } = [];
    public List<PlacementEntity> Placements { get; set; } = [];
    public List<QueueEntryEntity> QueueEntries { get; set; } = [];
}

/// <summary>One published version of the member agreement. Rows are only ever added, so a signature always points at the text that was signed.</summary>
public class AgreementEntity
{
    public int Version { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTimeOffset PublishedAt { get; set; }
    /// <summary>The Clerk id of the admin who published it; empty for the sample the first migration adds.</summary>
    public string PublishedBy { get; set; } = "";
}

/// <summary>
/// Every signature a member has given, kept for good. The member row holds only the one that counts now, which
/// staff clear when they publish a version everyone has to sign again; this table is the lasting record.
/// </summary>
public class AgreementSignatureEntity
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public int Version { get; set; }
    public string SignedName { get; set; } = "";
    public DateTimeOffset SignedAt { get; set; }
    public string? Ip { get; set; }
    public string? UserAgent { get; set; }
}

public class MemberSkillEntity
{
    public Guid MemberId { get; set; }
    /// <summary>0 = primary skill, 1 = second, 2 = third.</summary>
    public int Rank { get; set; }
    public Category Field { get; set; }
    public string Title { get; set; } = "";
    public int Years { get; set; }
}

public class CredentialEntity
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public CredentialKind Kind { get; set; }
    public string Name { get; set; } = "";
    public string Issuer { get; set; } = "";
    public string Year { get; set; } = "";
    public DateOnly? Expires { get; set; }
    public bool Verified { get; set; }
    public string? ProofKey { get; set; }
    public string? ProofName { get; set; }
    public string? ProofType { get; set; }
    public long? ProofSize { get; set; }
    public DateTimeOffset? UploadedAt { get; set; }
    /// <summary>Why staff could not accept the proof. Cleared by a new file, or when it is verified.</summary>
    public string? RejectedReason { get; set; }
    /// <summary>When the member was told it is about to expire. Cleared when the expiry date changes.</summary>
    public DateTimeOffset? ExpiryRemindedAt { get; set; }
}

public class PlacementEntity
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public Guid? OpeningId { get; set; }
    public string Title { get; set; } = "";
    public string EmployerName { get; set; } = "";
    public DateOnly Start { get; set; }
    public DateOnly? End { get; set; }
    public bool Reference { get; set; }
    public bool Hired { get; set; }
}

public class EmployerEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Contact { get; set; } = "";
    public string Email { get; set; } = "";
    public Location Location { get; set; }
    public DateTimeOffset Joined { get; set; }
}

public class OpeningEntity
{
    public Guid Id { get; set; }
    public Guid EmployerId { get; set; }
    public string Title { get; set; } = "";
    public Category Field { get; set; }
    public WorkKind Kind { get; set; }
    public CoverReason? CoverReason { get; set; }
    public Location Location { get; set; }
    public Workplace Workplace { get; set; }
    public OpeningHours Hours { get; set; }
    public DateOnly Start { get; set; }
    public DateOnly? End { get; set; }
    public long? PayAmount { get; set; }
    public PayPeriod? PayPeriod { get; set; }
    public string Summary { get; set; } = "";
    public string[] Requirements { get; set; } = [];
    public string[] RequiredCredentials { get; set; } = [];
    public int Spots { get; set; } = 1;
    public OpeningStatus Status { get; set; }
    public DateTimeOffset Posted { get; set; }
    public Origin Origin { get; set; }
    public DateTimeOffset? FeaturedUntil { get; set; }
    /// <summary>Both set for a rotation role, both null for a one-off line.</summary>
    public int? GroupSize { get; set; }
    public int? StintWeeks { get; set; }
    public string? Niche { get; set; }
    public bool OpenToAnyone { get; set; }

    public List<QueueEntryEntity> QueueEntries { get; set; } = [];
    public List<RoleApplicationEntity> Applications { get; set; } = [];
    public List<LineDecisionEntity> Decisions { get; set; } = [];
}

/// <summary>A company accepting someone into a rotation role's group, or not (see <see cref="JobRotator.Api.Domain.Decision"/>).</summary>
public class LineDecisionEntity
{
    public Guid OpeningId { get; set; }
    public Guid MemberId { get; set; }
    public bool Accepted { get; set; }
    public DateTimeOffset At { get; set; }
}

/// <summary>A member's request to join one role's line (see <see cref="JobRotator.Api.Domain.Application"/>).</summary>
public class RoleApplicationEntity
{
    public Guid OpeningId { get; set; }
    public Guid MemberId { get; set; }
    public DateTimeOffset AppliedAt { get; set; }
}

/// <summary>A company passing on the next person in a line, with its reason. Admins read these to spot unfair patterns.</summary>
public class PassEntity
{
    public Guid Id { get; set; }
    public Guid OpeningId { get; set; }
    public Guid EmployerId { get; set; }
    public Guid MemberId { get; set; }
    public string Reason { get; set; } = "";
    public DateTimeOffset At { get; set; }
}

/// <summary>A niche an admin added to a field, on top of the fixed list in <see cref="JobRotator.Api.Rotation.Niches"/>.</summary>
public class NicheEntity
{
    public Category Field { get; set; }
    public string Name { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

public class QueueEntryEntity
{
    public Guid OpeningId { get; set; }
    public Guid MemberId { get; set; }
    public int Tier { get; set; }
    public bool SameCity { get; set; }
    public QueueState State { get; set; }
    public DateTimeOffset? OfferedAt { get; set; }
    public DateTimeOffset? RespondBy { get; set; }
    public DateTimeOffset? RespondedAt { get; set; }
    public DateTimeOffset? RemindedAt { get; set; }
    public DateOnly? StintStart { get; set; }
    public DateOnly? StintEnd { get; set; }
    /// <summary>When the "your stint starts soon" email was claimed, so it goes out once.</summary>
    public DateTimeOffset? StintRemindedAt { get; set; }
    /// <summary>The member asked not to be offered this role.</summary>
    public bool LeftLine { get; set; }
    /// <summary>Order in the line, 0 first.</summary>
    public int Position { get; set; }
}

public class BuyoutEntity
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public Guid EmployerId { get; set; }
    public Guid? OpeningId { get; set; }
    public string Role { get; set; } = "";
    public long AmountCents { get; set; }
    public string Message { get; set; } = "";
    public BuyoutStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? RespondedAt { get; set; }
    /// <summary>When the company paid Job Rotator the amount it promised. Null until it does, or when it paid some other way.</summary>
    public DateTimeOffset? FundedAt { get; set; }
    /// <summary>When Job Rotator paid it on to the member.</summary>
    public DateTimeOffset? PaidAt { get; set; }
    /// <summary>The Stripe transfer that paid it into the member's own account. Null when staff paid it another way.</summary>
    public string? TransferId { get; set; }
    /// <summary>When the company was reminded that it has not paid an accepted buyout.</summary>
    public DateTimeOffset? UnpaidRemindedAt { get; set; }
}

public class SubscriptionEntity
{
    public Guid MemberId { get; set; }
    public MembershipId Plan { get; set; }
    public string? StripeCustomerId { get; set; }
    public string? StripeSubscriptionId { get; set; }
    public string Status { get; set; } = "";
    public DateTimeOffset? CurrentPeriodEnd { get; set; }
    /// <summary>The member cancelled: it stays paid until <see cref="CurrentPeriodEnd"/> and is not charged again.</summary>
    public bool CancelAtPeriodEnd { get; set; }
    /// <summary>When Stripe created the newest event applied to this row; older events are ignored. Null for rows from before it was tracked.</summary>
    public DateTimeOffset? LastEventAt { get; set; }
}

public class PaymentEntity
{
    public Guid Id { get; set; }
    /// <summary>"advert", "membership" or "buyout".</summary>
    public string Kind { get; set; } = "";
    /// <summary>The Checkout session, or for a monthly renewal the invoice, that was paid.</summary>
    public string StripeSessionId { get; set; } = "";
    public long AmountCents { get; set; }
    public string Currency { get; set; } = "CAD";
    public string Status { get; set; } = "";
    public Guid? EmployerId { get; set; }
    public Guid? MemberId { get; set; }
    public string PlanId { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

public class SubmissionEntity
{
    public Guid Id { get; set; }
    /// <summary>"contact", "sponsor", "startup", "talent", "subscribe" or "apply".</summary>
    public string Kind { get; set; } = "";
    /// <summary>JSON text, stored as jsonb.</summary>
    public string Payload { get; set; } = "{}";
    public string? FileKey { get; set; }
    public bool EmailSent { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    /// <summary>When staff marked it as dealt with.</summary>
    public DateTimeOffset? HandledAt { get; set; }
}

public class ApplicationEntity
{
    public Guid Id { get; set; }
    public string JobId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string CoverNote { get; set; } = "";
    public string? CvKey { get; set; }
    /// <summary>JSON text, stored as jsonb.</summary>
    /// <summary>Only on older applications, from when the site had a CV builder: the CV as JSON, kept so companies can still read it.</summary>
    public string? BuiltCv { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class AuditLogEntity
{
    public Guid Id { get; set; }
    public string ActorClerkId { get; set; } = "";
    public string Action { get; set; } = "";
    public string Target { get; set; } = "";
    public DateTimeOffset At { get; set; }
}

public class StripeEventEntity
{
    public string Id { get; set; } = "";
    public DateTimeOffset ReceivedAt { get; set; }
}
