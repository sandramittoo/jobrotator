using System.Text.Json.Serialization;

namespace JobRotator.Api.Domain;

// Mirrors src/lib/platform/types.ts field for field. Money is integer cents.

public record Skill(Category Field, string Title, int Years);

public record ProofMeta(string Name, long Size, string Type, DateTimeOffset UploadedAt);

public record Credential(
    Guid Id,
    CredentialKind Kind,
    string Name,
    string Issuer,
    string Year,
    DateOnly? Expires,
    bool Verified,
    ProofMeta? Proof);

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
    IReadOnlyList<Placement> Placements);

public record Employer(
    Guid Id,
    string Name,
    string Contact,
    string Email,
    Location Location,
    DateTimeOffset Joined);

public record Pay(long Amount, PayPeriod Period);

/// <summary>Tier: 0 = matched on the primary skill, 1 = second, 2 = third.</summary>
public record QueueEntry(
    Guid MemberId,
    int Tier,
    bool SameCity,
    QueueState State,
    DateTimeOffset? OfferedAt,
    DateTimeOffset? RespondBy,
    DateTimeOffset? RespondedAt);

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
    IReadOnlyList<QueueEntry> Queue);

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
    int Spots);
