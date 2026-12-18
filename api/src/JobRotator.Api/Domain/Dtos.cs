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

/// <summary>
/// One thing that happened on an employer's opening. Only the line position ("Candidate 3") is given,
/// and a first name once that person said yes; no contact details or last names.
/// </summary>
public record EmployerEvent(string Kind, DateTimeOffset At, Guid OpeningId, string Title, int? Candidate, string? FirstName, int? Matched);

/// <summary>The open offer closest to its deadline, for the employer's header.</summary>
public record NextOffer(Guid OpeningId, string Title, int Candidate, int InLine, DateTimeOffset RespondBy);

public record EmployerActivity(IReadOnlyList<EmployerEvent> Events, NextOffer? Next);
