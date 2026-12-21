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
    DateTimeOffset? RespondBy,
    DateOnly? StintStart,
    DateOnly? StintEnd);

/// <summary>
/// One place in an opening's line as its employer sees it: first name and skills only, and the first name is null
/// until that person accepts. A booked stint carries its dates.
/// </summary>
public record LineEntry(
    string? FirstName,
    IReadOnlyList<Skill> Skills,
    int Tier,
    bool SameCity,
    QueueState State,
    DateTimeOffset? OfferedAt,
    DateTimeOffset? RespondBy,
    DateOnly? StintStart,
    DateOnly? StintEnd);

/// <summary>Where a member stands in a rotation group: their turn of the group, for "You are 3rd of 6".</summary>
public record MemberTurn(int Turn, int Of, int StintWeeks);

/// <summary>A stint the member has booked (or is working), for "Your stint: Jan 5 to Jan 18".</summary>
public record MemberStint(Guid OpeningId, string Title, string Employer, DateOnly Start, DateOnly End);

/// <summary>An open role a member can apply to, or has applied to. InLine: the application has put them in its line.</summary>
public record RoleToApply(JobRotator.Api.Endpoints.OpeningSummary Opening, string Employer, bool Applied, bool InLine);

/// <summary>A company passing on someone, as admins see it, with the groups that person belongs to.</summary>
public record PassView(
    Guid Id, DateTimeOffset At, Guid OpeningId, string Title, string Employer, Guid MemberId, string MemberName,
    IReadOnlyList<Group> Groups, string Reason);

/// <summary>The niches of one field: the fixed list, then any an admin added.</summary>
public record FieldNiches(Category Field, IReadOnlyList<string> Niches);

public record PlacedPerson(Guid MemberId, string FirstName, string Title, DateOnly Start, DateOnly? End);

/// <summary>
/// One thing that happened on an employer's opening. Only the line position ("Candidate 3") is given,
/// and a first name once that person said yes; no contact details or last names.
/// </summary>
public record EmployerEvent(string Kind, DateTimeOffset At, Guid OpeningId, string Title, int? Candidate, string? FirstName, int? Matched);

/// <summary>The open offer closest to its deadline, for the employer's header.</summary>
public record NextOffer(Guid OpeningId, string Title, int Candidate, int InLine, DateTimeOffset RespondBy);

public record EmployerActivity(IReadOnlyList<EmployerEvent> Events, NextOffer? Next);
