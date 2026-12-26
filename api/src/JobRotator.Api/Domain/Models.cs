using System.Text.Json.Serialization;

namespace JobRotator.Api.Domain;

// Mirrors src/lib/platform/types.ts field for field. Money is integer cents.

public record Skill(Category Field, string Title, int Years);

public record ProofMeta(string Name, long Size, string Type, DateTimeOffset UploadedAt);

/// <summary>
/// The resume file on a member's profile.
/// Only its details; the file itself is opened through a short-lived link.
/// </summary>
/// <param name="OnCard">Anyone who scans the member's card can open it.</param>
public record ResumeMeta(string Name, long Size, DateTimeOffset UploadedAt, bool OnCard);

public record Credential(
    Guid Id,
    CredentialKind Kind,
    string Name,
    string Issuer,
    string Year,
    DateOnly? Expires,
    bool Verified,
    ProofMeta? Proof,
    string? RejectedReason = null);

public record Placement(
    Guid Id,
    [property: JsonConverter(typeof(NoOpeningConverter))] Guid OpeningId,
    string Title,
    string Employer,
    DateOnly Start,
    DateOnly? End,
    bool Reference,
    bool Hired);

public record Member(
    Guid Id,
    string Name,
    string Email,
    string Phone,
    Location Location,
    bool AnyLocation,
    string Headline,
    string About,
    IReadOnlyList<Skill> Skills,
    IReadOnlyList<Credential> Credentials,
    IReadOnlyList<WorkKind> Kinds,
    Hours Hours,
    DateOnly AvailableFrom,
    IReadOnlyList<Group> Groups,
    string ReferredBy,
    MembershipId Plan,
    MemberStatus Status,
    DateTimeOffset Joined,
    DateTimeOffset? LastPlaced,
    IReadOnlyList<Placement> Placements,
    SignedAgreement? Agreement,
    DateTimeOffset? PhoneVerifiedAt,
    ResumeMeta? Resume = null);

/// <summary>The member agreement as the member signed it: which version, the full name they typed as their signature, and when.</summary>
public record SignedAgreement(int Version, string SignedName, DateTimeOffset SignedAt);

/// <summary>A published version of the member agreement. Each version is kept, so what someone signed can always be shown.</summary>
public record Agreement(int Version, string Title, string Body, DateTimeOffset PublishedAt);

public record Employer(
    Guid Id,
    string Name,
    string Contact,
    string Email,
    Location Location,
    DateTimeOffset Joined);

public record Pay(long Amount, PayPeriod Period);

/// <summary>
/// Tier: 0 = matched on the primary skill, 1 = second, 2 = third. A yes to a rotation role books a stint, from
/// <paramref name="StintStart"/> to <paramref name="StintEnd"/> inclusive; other entries have no stint. <paramref name="LeftLine"/> marks someone who asked
/// not to be offered this role, which holds across rounds.
/// </summary>
public record QueueEntry(
    Guid MemberId,
    int Tier,
    bool SameCity,
    QueueState State,
    DateTimeOffset? OfferedAt,
    DateTimeOffset? RespondBy,
    DateTimeOffset? RespondedAt,
    DateOnly? StintStart = null,
    DateOnly? StintEnd = null,
    bool LeftLine = false);

/// <summary>
/// A role worked in turns: a group of <paramref name="GroupSize"/> people (5 to 7) each works a stint of
/// <paramref name="StintWeeks"/> weeks (2 to 13), then goes to the back of the line and can rotate again.
/// </summary>
public record RotationPlan(int GroupSize, int StintWeeks)
{
    public const int MinGroup = 5;
    public const int MaxGroup = 7;
    public const int MinWeeks = 2;
    public const int MaxWeeks = 13;
}

/// <summary>A member who asked to join one role's line, which can take them outside their usual niche.</summary>
public record Application(Guid MemberId, DateTimeOffset AppliedAt);

/// <summary>
/// The company's answer on one person for a rotation role: in the group or not. It lasts for as long as the role does,
/// across rounds, until the company changes it.
/// </summary>
public record Decision(Guid MemberId, bool Accepted, DateTimeOffset At);

public record Opening(
    Guid Id,
    Guid EmployerId,
    string Title,
    Category Field,
    WorkKind Kind,
    CoverReason? CoverReason,
    Location Location,
    Workplace Workplace,
    OpeningHours Hours,
    DateOnly Start,
    DateOnly? End,
    Pay? Pay,
    string Summary,
    IReadOnlyList<string> Requirements,
    IReadOnlyList<string> RequiredCredentials,
    int Spots,
    OpeningStatus Status,
    DateTimeOffset Posted,
    Origin Origin,
    IReadOnlyList<QueueEntry> Queue,
    RotationPlan? Rotation = null,
    string? Niche = null,
    bool OpenToAnyone = false,
    IReadOnlyList<Application>? Applicants = null,
    IReadOnlyList<Decision>? Decisions = null)
{
    /// <summary>
    /// Null for a one-off line (cover and the like). A rotation role keeps one person on a stint at a time, with the
    /// next stint booked ahead.
    /// </summary>
    public RotationPlan? Rotation { get; init; } = Rotation;

    /// <summary>When set, only people with this niche in the role's field match (or who applied). Null matches the whole field.</summary>
    public string? Niche { get; init; } = Niche;

    /// <summary>Entry-level work: every available person in reach matches, whatever their skills.</summary>
    public bool OpenToAnyone { get; init; } = OpenToAnyone;

    public IReadOnlyList<Application> Applicants { get; init; } = Applicants ?? [];

    /// <summary>Rotation roles only: who the company has accepted into the group, and who it has not.</summary>
    public IReadOnlyList<Decision> Decisions { get; init; } = Decisions ?? [];
}

public record Buyout(
    Guid Id,
    Guid MemberId,
    Guid EmployerId,
    Guid? OpeningId,
    string Role,
    long Amount,
    string Message,
    BuyoutStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RespondedAt,
    DateTimeOffset? PaidAt);

/// <summary>What an employer (or admin) supplies to post an opening; the engine sets the rest.</summary>
public record NewOpening(
    Guid EmployerId,
    string Title,
    Category Field,
    WorkKind Kind,
    CoverReason? CoverReason,
    Location Location,
    Workplace Workplace,
    OpeningHours Hours,
    DateOnly Start,
    DateOnly? End,
    Pay? Pay,
    string Summary,
    IReadOnlyList<string> Requirements,
    IReadOnlyList<string> RequiredCredentials,
    int Spots,
    RotationPlan? Rotation = null,
    string? Niche = null,
    bool OpenToAnyone = false);
