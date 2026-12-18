namespace JobRotator.Api.Engine;

/// <summary>A new offer the engine made: the member has until <see cref="RespondBy"/> to answer.</summary>
public record OfferEvent(Guid MemberId, Guid OpeningId, DateTimeOffset RespondBy);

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
}

public sealed class EngineException(EngineError error, IReadOnlyList<OfferEvent>? offers = null) : Exception(error.ToString())
{
    public EngineError Error { get; } = error;

    /// <summary>
    /// Offers made by a change that was committed before the error was raised (only with
    /// <see cref="EngineError.OfferEnded"/>: the line moved on to the next person, who still needs telling).
    /// </summary>
    public IReadOnlyList<OfferEvent> Offers { get; } = offers ?? [];
}
