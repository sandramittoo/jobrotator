using JobRotator.Api.Domain;

namespace JobRotator.Api.Rotation;

public record QueueCounts(int Waiting, int Offered, int Accepted, int Passed);

/// <summary>
/// The rotation: who is offered an opening, in what order, and what happens when someone says no.
/// Port of src/lib/platform/rotation.ts (offerWindowHours to queueCounts). Pure functions: nothing
/// reads a clock or mutates its input.
///
/// The order is fixed by rules, never by hand:
///   1. Skill match: primary skill first, then second, then third.
///   2. People in the same city before people who would travel.
///   3. Whoever has waited longest since their last placement.
///   4. Whoever joined first (then Id, so the order never depends on input order).
/// The membership plan never changes anyone's place.
/// </summary>
public static class Queue
{
    /// <summary>How long someone has to answer an offer before it moves to the next person.</summary>
    public const int OfferHours = 48;

    /// <summary>
    /// The answer window fits the urgency: up to two days for work that starts later, half the time
    /// left when it starts sooner, and two hours for same-day cover such as a sick day.
    /// </summary>
    public static int OfferWindowHours(Opening opening, DateTimeOffset now)
    {
        var startsIn = (BusinessClock.StartOfWork(opening.Start) - now).TotalHours;
        if (startsIn <= 12) return 2;
        return (int)Math.Min(OfferHours, Math.Max(4, Math.Floor(startsIn / 2)));
    }

    public static IComparer<Member> Compare(Opening opening) => Comparer<Member>.Create((a, b) =>
    {
        var tier = (Eligibility.MatchTier(a, opening) ?? 9).CompareTo(Eligibility.MatchTier(b, opening) ?? 9);
        if (tier != 0) return tier;
        var city = (b.Location == opening.Location).CompareTo(a.Location == opening.Location);
        if (city != 0) return city;
        var wait = WaitingSince(a).CompareTo(WaitingSince(b));
        if (wait != 0) return wait;
        var joined = a.Joined.CompareTo(b.Joined);
        return joined != 0 ? joined : a.Id.CompareTo(b.Id);
    });

    private static DateTimeOffset WaitingSince(Member m) => m.LastPlaced ?? m.Joined;

    /// <summary>
    /// Rebuilds the line for an opening. Anyone already offered or who has answered keeps their place;
    /// new matches join the waiting part of the line in rule order, so nobody can be pushed ahead of
    /// an offer already made. Settled entries for members who no longer exist are dropped.
    /// </summary>
    public static IReadOnlyList<QueueEntry> Build(Opening opening, IReadOnlyList<Member> members)
    {
        var ids = members.Select(m => m.Id).ToHashSet();
        var settled = opening.Queue.Where(e => e.State != QueueState.Waiting).ToList();
        var settledIds = settled.Select(e => e.MemberId).ToHashSet();

        var waiting = members
            .Where(m => !settledIds.Contains(m.Id) && Eligibility.IsEligible(m, opening))
            .Order(Compare(opening))
            .Select(m => new QueueEntry(
                m.Id,
                Eligibility.MatchTier(m, opening) ?? 2,
                m.Location == opening.Location,
                QueueState.Waiting,
                null,
                null,
                null));

        return [.. settled.Where(e => ids.Contains(e.MemberId)), .. waiting];
    }

    /// <summary>
    /// Moves an opening forward: expires offers nobody answered in time, then offers the next people
    /// in line until every spot has an offer or a yes.
    /// </summary>
    public static Opening Advance(Opening opening, DateTimeOffset now)
    {
        if (opening.Status != OpeningStatus.Open) return opening;

        var queue = opening.Queue
            .Select(e => e.State == QueueState.Offered && e.RespondBy is { } by && by < now
                ? e with { State = QueueState.Expired, RespondedAt = by }
                : e)
            .ToList();

        var accepted = queue.Count(e => e.State == QueueState.Accepted);
        if (accepted >= opening.Spots) return opening with { Queue = queue, Status = OpeningStatus.Filled };

        var outstanding = queue.Count(e => e.State == QueueState.Offered);
        var respondBy = now.AddHours(OfferWindowHours(opening, now));
        for (var i = 0; i < queue.Count; i++)
        {
            if (queue[i].State != QueueState.Waiting || accepted + outstanding >= opening.Spots) continue;
            outstanding++;
            queue[i] = queue[i] with { State = QueueState.Offered, OfferedAt = now, RespondBy = respondBy };
        }

        return opening with { Queue = queue };
    }

    public static Opening Respond(Opening opening, Guid memberId, bool accept, DateTimeOffset now)
    {
        var queue = opening.Queue
            .Select(e => e.MemberId == memberId && e.State == QueueState.Offered
                ? e with { State = accept ? QueueState.Accepted : QueueState.Declined, RespondedAt = now }
                : e)
            .ToList();
        return Advance(opening with { Queue = queue }, now);
    }

    /// <summary>Takes a member's offer back (they paused or were removed): the same as them declining.</summary>
    public static Opening WithdrawOffers(Opening opening, Guid memberId, DateTimeOffset now) =>
        Respond(opening, memberId, accept: false, now);

    /// <summary>Where a member stands for an opening: 1 means they are next, or holding the offer.</summary>
    public static int? PlaceInLine(Opening opening, Guid memberId)
    {
        if (opening.Status != OpeningStatus.Open) return null;
        var live = opening.Queue.Where(e => e.State is QueueState.Waiting or QueueState.Offered).ToList();
        var i = live.FindIndex(e => e.MemberId == memberId);
        return i == -1 ? null : i + 1;
    }

    public static QueueCounts Counts(Opening opening)
    {
        int Count(QueueState s) => opening.Queue.Count(e => e.State == s);
        return new QueueCounts(
            Count(QueueState.Waiting),
            Count(QueueState.Offered),
            Count(QueueState.Accepted),
            Count(QueueState.Declined) + Count(QueueState.Expired));
    }
}
