using JobRotator.Api.Domain;

namespace JobRotator.Api.Rotation;

public record QueueCounts(int Waiting, int Offered, int Accepted, int Passed);

/// <summary>
/// The rotation: who is offered an opening, in what order, and what happens when someone says no.
/// Port of src/lib/platform/rotation.ts (offerWindowHours to queueCounts). Pure functions: nothing
/// reads a clock or mutates its input.
///
/// The order is fixed by rules, never by hand. For a one-off line:
///   1. Skill match: primary skill first, then second, then third (people who only applied come after).
///   2. People in the same city before people who would travel.
///   3. Whoever has waited longest since their last placement.
///   4. Whoever joined first (then Id, so the order never depends on input order).
/// For a rotation role, where everyone gets a turn:
///   1. Whoever has waited longest since their last placement, or since they joined.
///   2. The earlier application to this role (people matched without applying count from when they started waiting).
///   3. Whoever joined first (then Id).
/// The membership plan never changes anyone's place.
///
/// A rotation role books one stint at a time, the one under way and the next ahead (<see cref="BookAhead"/>), each
/// starting the day after the last booked one ends. When a stint ends a new round starts: the person who worked it
/// and everyone who said no or was passed over go back to the line.
///
/// Someone who has said yes is only busy on the dates they booked: until that work starts they stay in other lines,
/// and are left out only of work whose dates overlap it (<see cref="WorkDates"/>).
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
        var start = opening.Rotation is null ? opening.Start : NextStintStart(opening, now);
        var startsIn = (BusinessClock.StartOfWork(start) - now).TotalHours;
        if (startsIn <= 12) return 2;
        return (int)Math.Min(OfferHours, Math.Max(4, Math.Floor(startsIn / 2)));
    }

    public static IComparer<Member> Compare(Opening opening) => opening.Rotation is null ? CompareOneOff(opening) : CompareTurns(opening);

    private static IComparer<Member> CompareTurns(Opening opening) => Comparer<Member>.Create((a, b) =>
    {
        var wait = WaitingSince(a).CompareTo(WaitingSince(b));
        if (wait != 0) return wait;
        var applied = AppliedAt(opening, a).CompareTo(AppliedAt(opening, b));
        if (applied != 0) return applied;
        var joined = a.Joined.CompareTo(b.Joined);
        return joined != 0 ? joined : a.Id.CompareTo(b.Id);
    });

    private static DateTimeOffset AppliedAt(Opening opening, Member m) =>
        opening.Applicants.FirstOrDefault(x => x.MemberId == m.Id)?.AppliedAt ?? WaitingSince(m);

    private static IComparer<Member> CompareOneOff(Opening opening) => Comparer<Member>.Create((a, b) =>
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
    public static IReadOnlyList<QueueEntry> Build(Opening opening, IReadOnlyList<Member> members, DateTimeOffset now)
    {
        var ids = members.Select(m => m.Id).ToHashSet();
        var settled = opening.Queue.Where(e => e.State != QueueState.Waiting).ToList();
        var settledIds = settled.Select(e => e.MemberId).ToHashSet();
        var (from, to) = WorkDates(opening, now);

        var waiting = members
            .Where(m => !settledIds.Contains(m.Id) && Eligibility.IsEligible(m, opening) && !Booked(m, from, to))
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
        if (opening.Rotation is not null) return AdvanceTurns(opening with { Queue = queue }, now);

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

    /// <summary>How many stints a rotation role books at once: the one under way and the next.</summary>
    public const int BookAhead = 2;

    /// <summary>Offers the next stint to the first person waiting, one offer at a time, while fewer than <see cref="BookAhead"/> are booked.</summary>
    private static Opening AdvanceTurns(Opening opening, DateTimeOffset now)
    {
        var queue = opening.Queue.ToList();
        var today = BusinessClock.Today(now);
        var booked = queue.Count(e => e.State == QueueState.Accepted && e.StintEnd >= today);
        var next = NextStintStart(opening, now);
        var i = queue.FindIndex(e => e.State == QueueState.Waiting);
        if (i < 0 || booked >= BookAhead || queue.Any(e => e.State == QueueState.Offered) || opening.End < next) return opening;
        queue[i] = queue[i] with { State = QueueState.Offered, OfferedAt = now, RespondBy = now.AddHours(OfferWindowHours(opening, now)) };
        return opening with { Queue = queue };
    }

    /// <summary>The first day the next stint can start: after the last one booked, and never before the role starts or today.</summary>
    public static DateOnly NextStintStart(Opening opening, DateTimeOffset now)
    {
        var start = opening.Start;
        var today = BusinessClock.Today(now);
        if (today > start) start = today;
        foreach (var e in opening.Queue)
        {
            if (e is { State: QueueState.Accepted, StintEnd: { } end } && end >= start) start = end.AddDays(1);
        }
        return start;
    }

    /// <summary>
    /// The dates the next offer on this role is for: the next stint of a rotation role, or what is left of a one-off
    /// role (from today when it is already under way). A null end means the work has no end date.
    /// </summary>
    public static (DateOnly From, DateOnly? To) WorkDates(Opening opening, DateTimeOffset now)
    {
        if (opening.Rotation is { } plan)
        {
            var (start, end) = NextStint(opening, plan, now);
            return (start, end);
        }
        var today = BusinessClock.Today(now);
        return (opening.Start > today ? opening.Start : today, opening.End);
    }

    /// <summary>Whether any work the member has said yes to overlaps these dates (a null end runs on with no end).</summary>
    public static bool Booked(Member member, DateOnly from, DateOnly? to) =>
        member.Placements.Any(p => Overlaps(p.Start, p.End, from, to));

    public static bool Overlaps(DateOnly aStart, DateOnly? aEnd, DateOnly bStart, DateOnly? bEnd) =>
        aStart <= (bEnd ?? DateOnly.MaxValue) && bStart <= (aEnd ?? DateOnly.MaxValue);

    /// <summary>Whether the member is working today: one of their placements covers it.</summary>
    public static bool WorkingOn(Member member, DateOnly today) =>
        member.Placements.Any(p => Overlaps(p.Start, p.End, today, today));

    /// <summary>The stint a yes books now: from <see cref="NextStintStart"/>, for the plan's weeks, cut short by the role's end date.</summary>
    public static (DateOnly Start, DateOnly End) NextStint(Opening opening, RotationPlan plan, DateTimeOffset now)
    {
        var start = NextStintStart(opening, now);
        var end = start.AddDays(7 * plan.StintWeeks - 1);
        if (opening.End is { } last && end > last) end = last < start ? start : last;
        return (start, end);
    }

    /// <summary>
    /// Starts a new round of a rotation role once a stint has ended: the person who worked it goes back to the line
    /// (when they are free again), and so does everyone who said no, let the offer run out or was passed over.
    /// </summary>
    public static Opening EndStints(Opening opening, DateTimeOffset now)
    {
        if (opening.Rotation is null) return opening;
        var today = BusinessClock.Today(now);
        if (!opening.Queue.Any(e => e is { State: QueueState.Accepted, StintEnd: { } end } && end < today)) return opening;
        return opening with
        {
            Queue = [.. opening.Queue.Where(e => e.State is QueueState.Waiting or QueueState.Offered || (e.State == QueueState.Accepted && e.StintEnd >= today))],
        };
    }

    /// <summary>
    /// The rotation group, in turn order: people booked for a stint (soonest first), then whoever holds the offer, then
    /// the line, up to the group size. Empty for a one-off line or a role that is not open.
    /// </summary>
    public static IReadOnlyList<QueueEntry> Group(Opening opening, DateTimeOffset now)
    {
        if (opening.Rotation is not { } plan || opening.Status != OpeningStatus.Open) return [];
        var today = BusinessClock.Today(now);
        var booked = opening.Queue.Where(e => e.State == QueueState.Accepted && e.StintEnd >= today).OrderBy(e => e.StintStart);
        var live = opening.Queue.Where(e => e.State == QueueState.Offered).Concat(opening.Queue.Where(e => e.State == QueueState.Waiting));
        return [.. booked.Concat(live).Take(plan.GroupSize)];
    }

    /// <summary>
    /// The company passes on the next person: whoever holds the offer, or else the first in line. They are not offered
    /// this role again this round, and the line moves on. Skipped is null when nobody is next.
    /// </summary>
    public static (Opening Opening, Guid? Skipped) Skip(Opening opening, DateTimeOffset now)
    {
        if (opening.Status != OpeningStatus.Open) return (opening, null);
        var next = opening.Queue.FirstOrDefault(e => e.State == QueueState.Offered) ?? opening.Queue.FirstOrDefault(e => e.State == QueueState.Waiting);
        if (next is null) return (opening, null);
        var queue = opening.Queue
            .Select(e => e.MemberId == next.MemberId ? e with { State = QueueState.Skipped, RespondedAt = now } : e)
            .ToList();
        return (Advance(opening with { Queue = queue }, now), next.MemberId);
    }

    public static Opening Respond(Opening opening, Guid memberId, bool accept, DateTimeOffset now)
    {
        // A yes to a rotation role books the next stint, worked out before this entry counts as booked.
        (DateOnly Start, DateOnly End)? stint = accept && opening.Rotation is { } plan ? NextStint(opening, plan, now) : null;
        var queue = opening.Queue
            .Select(e => e.MemberId == memberId && e.State == QueueState.Offered
                ? e with
                {
                    State = accept ? QueueState.Accepted : QueueState.Declined,
                    RespondedAt = now,
                    StintStart = stint?.Start,
                    StintEnd = stint?.End,
                }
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
            Count(QueueState.Declined) + Count(QueueState.Expired) + Count(QueueState.Skipped));
    }
}
