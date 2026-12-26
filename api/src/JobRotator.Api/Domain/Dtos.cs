using System.Text.Json.Serialization;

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
    DateOnly? StintEnd,
    bool? Approved = null,
    bool HasResume = false);

/// <summary>
/// One place in an opening's line as its employer sees it: first name and skills, never a surname or contact details.
/// The name and <paramref name="MemberId"/> are null until this person is offered the role, applies to it, or is in
/// line for a rotation role, where the company chooses who joins the group (see <c>Queue.NameShown</c>).
/// <paramref name="Approved"/> is null while the company has not decided, and always null on a one-off line.
/// A booked stint carries its dates.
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
    DateOnly? StintEnd,
    Guid? MemberId = null,
    bool? Approved = null,
    bool Applied = false,
    bool HasResume = false,
    PersonContact? Contact = null);

/// <summary>Someone who applied to this opening from the job board, as its employer sees them. They agreed to share these details with it.</summary>
public record JobBoardApplicant(
    Guid Id, string Name, string Email, string Phone, string CoverNote, bool HasCv, System.Text.Json.Nodes.JsonNode? BuiltCv, DateTimeOffset CreatedAt);

/// <summary>Where a member stands in a rotation group: their turn of the group, for "You are 3rd of 6".</summary>
public record MemberTurn(int Turn, int Of, int StintWeeks);

/// <summary>A stint the member has booked (or is working), for "Your stint: Jan 5 to Jan 18".</summary>
/// <summary>Work the member said yes to that is under way or still to come: a stint, or a one-off role.</summary>
/// <param name="End">Null when it has no end date.</param>
/// <param name="Rotation">One of the turns in a rotation group.</param>
/// <param name="Contact">Who to talk to at the company, by name, with their email.</param>
public record MemberWork(
    Guid OpeningId, string Title, string Employer, DateOnly Start, DateOnly? End, bool Rotation, Location Location, Workplace Workplace, Pay? Pay, string Contact, string ContactEmail);

public record MemberStint(Guid OpeningId, string Title, string Employer, DateOnly Start, DateOnly End);

/// <summary>
/// An open role a member can apply to, or has applied to. InLine: the application has put them in its line. InReview:
/// they are in the line of a rotation role whose company has not accepted them into the group yet.
/// </summary>
public record RoleToApply(JobRotator.Api.Endpoints.OpeningSummary Opening, string Employer, bool Applied, bool InLine, bool InReview, int InLineNow);

/// <summary>A company passing on someone, as admins see it, with the groups that person belongs to.</summary>
public record PassView(
    Guid Id, DateTimeOffset At, Guid OpeningId, string Title, string Employer, Guid MemberId, string MemberName,
    IReadOnlyList<Group> Groups, string Reason);

/// <summary>The niches of one field: the fixed list, then any an admin added.</summary>
public record FieldNiches(Category Field, IReadOnlyList<string> Niches);

/// <param name="Id">The placement, which is what a reference is given for.</param>
public record PlacedPerson(Guid MemberId, string FirstName, string Title, DateOnly Start, DateOnly? End, Guid Id, Guid OpeningId, bool Reference, bool Hired);

/// <summary>How to reach someone, shared only between two sides who have agreed on work.</summary>
public record PersonContact(string Name, string Email, string Phone);

/// <summary>
/// One thing that happened on an employer's opening. Only the line position ("Candidate 3") is given,
/// and a first name once that person was offered it; no contact details or last names.
/// </summary>
public record EmployerEvent(string Kind, DateTimeOffset At, Guid OpeningId, string Title, int? Candidate, string? FirstName, int? Matched);

/// <summary>The open offer closest to its deadline, for the employer's header.</summary>
public record NextOffer(Guid OpeningId, string Title, int Candidate, int InLine, DateTimeOffset RespondBy, string? FirstName = null);

public record EmployerActivity(IReadOnlyList<EmployerEvent> Events, NextOffer? Next);
