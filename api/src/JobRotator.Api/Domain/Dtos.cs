namespace JobRotator.Api.Domain;

/// <summary>One person in an opening's line, as an admin sees them: the full name, in line order.</summary>
public record AdminLineEntry(
    Guid MemberId,
    string Name,
    int Position,
    int Tier,
    bool SameCity,
    QueueState State,
    DateTimeOffset? OfferedAt,
    DateTimeOffset? RespondBy);

/// <summary>One person in an opening's line, as an employer may see them: first name and skills only.</summary>
public record LineEntry(
    string FirstName,
    IReadOnlyList<Skill> Skills,
    int Tier,
    bool SameCity,
    QueueState State,
    DateTimeOffset? OfferedAt,
    DateTimeOffset? RespondBy);

public record PlacedPerson(Guid MemberId, string FirstName, string Title, DateOnly Start, DateOnly? End);
