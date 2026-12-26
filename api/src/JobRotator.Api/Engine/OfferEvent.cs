namespace JobRotator.Api.Engine;

/// <summary>What a member or a company is emailed about.</summary>
public enum NoticeKind
{
    /// <summary>A new offer: the member has until RespondBy to answer.</summary>
    Offer,
    /// <summary>They joined a rotation group: <see cref="OfferEvent.Turn"/> of <see cref="OfferEvent.Of"/>.</summary>
    InGroup,
    /// <summary>Their stint ended and they are back in the role's line, to rotate again later.</summary>
    BackInLine,
    /// <summary>
    /// They were waiting in a rotation group and are no longer in it: they said yes to other work (<see cref="OfferEvent.Because"/>),
    /// or people who have waited longer are now ahead of them. They keep their place in line.
    /// </summary>
    LeftGroup,
    /// <summary>
    /// For the company, not the member: someone new is waiting for it to accept them into a rotation group, and nobody
    /// was before. <see cref="OfferEvent.Of"/> is how many are waiting.
    /// </summary>
    ToReview,
    /// <summary>The member said yes. Both sides get the dates and each other's contact details.</summary>
    Booked,
    /// <summary>For the company: the member is leaving its work, on <see cref="OfferEvent.LastDay"/>, or will not start (null).</summary>
    WorkLeft,
    /// <summary>The company ended the member's work, on <see cref="OfferEvent.LastDay"/>, or cancelled it before it started (null).</summary>
    WorkEnded,
    /// <summary>The company raised the pay on work the member has booked.</summary>
    PayRaised,
    /// <summary>For the company: nobody is left in line and the work is not filled.</summary>
    RanDry,
    /// <summary>For the company: the role's end date has passed, so it is closed.</summary>
    Finished,
}

/// <summary>
/// Something the engine did that a member should hear about, sent once the change has committed. Most are new offers;
/// rotation roles also report a member joining a group (with their turn), leaving it, or going back to the line after a
/// stint. <see cref="Because"/> is the other role whose work took them out of a group. Events for the company carry no member, or the member they are about.
/// </summary>
public record OfferEvent(Guid MemberId, Guid OpeningId, DateTimeOffset RespondBy, NoticeKind Kind = NoticeKind.Offer, int Turn = 0, int Of = 0, Guid? Because = null,
    DateOnly? LastDay = null, string? Reason = null);

/// <summary>What one run of the worker did.</summary>
public record TickReport(int Expired, int Freed, IReadOnlyList<OfferEvent> Offers);

public enum EngineError
{
    /// <summary>The opening, member or buyout does not exist (or is not this member's).</summary>
    NotFound,
    /// <summary>The offer ran out before the answer arrived (or had already been expired by the worker); it is expired and the line has moved on.</summary>
    OfferEnded,
    /// <summary>This member holds no offer for this opening, or the opening is no longer open.</summary>
    NotOffered,
    /// <summary>This offer or buyout has already been answered.</summary>
    AlreadyAnswered,
    /// <summary>The member has already been hired, so they cannot accept another buyout.</summary>
    AlreadyHired,
    /// <summary>The member is already in this role's line, or does not meet its hard requirements (certificates, hours, location, start date).</summary>
    CannotApply,
    /// <summary>The role has no group to accept people into (a one-off line), or it is filled or closed.</summary>
    NothingToDecide,
}

/// <summary>What a company can change on an opening it has posted.</summary>
public record OpeningEdit(string Title, string Summary, IReadOnlyList<string> Requirements, Domain.Pay? Pay, DateOnly Start, DateOnly? End);

public sealed class EngineException(EngineError error, IReadOnlyList<OfferEvent>? offers = null) : Exception(error.ToString())
{
    public EngineError Error { get; } = error;

    /// <summary>
    /// Offers made by a change that was committed before the error was raised (only with
    /// <see cref="EngineError.OfferEnded"/>: the line moved on to the next person, who still needs telling).
    /// </summary>
    public IReadOnlyList<OfferEvent> Offers { get; } = offers ?? [];
}
