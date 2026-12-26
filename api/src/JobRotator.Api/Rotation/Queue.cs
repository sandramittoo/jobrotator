using JobRotator.Api.Domain;

namespace JobRotator.Api.Rotation;

/// <summary>ToReview counts the people waiting in a rotation role's line whom the company has not accepted or turned down yet.</summary>
public record QueueCounts(int Waiting, int Offered, int Accepted, int Passed, int ToReview = 0);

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
/// On a rotation role the company chooses who joins its group (<see cref="Decide"/>): only people it has accepted are
/// offered stints, and among them the order above still decides whose turn is next. Nobody is offered a rotation role
/// before that. One-off lines have no such step, as cover has to move quickly.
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
            .Where(m => !settledIds.Contains(m.Id) && !TurnedDown(opening, m.Id) && Eligibility.IsEligible(m, opening) && !Booked(m, from, to))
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

    /// <summary>Offers the next stint to the first accepted person waiting, one offer at a time, while fewer than <see cref="BookAhead"/> are booked.</summary>
    private static Opening AdvanceTurns(Opening opening, DateTimeOffset now)
    {
        var queue = opening.Queue.ToList();
        var today = BusinessClock.Today(now);
        // Someone on their last day does not count, so whoever covers the days after it is asked today.
        var booked = queue.Count(e => e.State == QueueState.Accepted && e.StintEnd > today);
        var next = NextStintStart(opening, now);
        var i = queue.FindIndex(e => e.State == QueueState.Waiting && Approved(opening, e.MemberId));
        if (i < 0 || booked >= BookAhead || queue.Any(e => e.State == QueueState.Offered) || opening.End < next) return opening;
        queue[i] = queue[i] with { State = QueueState.Offered, OfferedAt = now, RespondBy = now.AddHours(OfferWindowHours(opening, now)) };
        return opening with { Queue = queue };
    }

    /// <summary>The first day the next stint can start: see <see cref="NextStint(DateOnly, DateOnly?, int, IEnumerable{ValueTuple{DateOnly, DateOnly}}, DateOnly)"/>.</summary>
    public static DateOnly NextStintStart(Opening opening, DateTimeOffset now) => NextStint(opening, opening.Rotation!, now).Start;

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

    /// <summary>The shortest gap worth offering someone. A shorter one waits for whoever is booked next.</summary>
    public const int MinGapDays = 7;

    /// <summary>The stint a yes books now.</summary>
    public static (DateOnly Start, DateOnly End) NextStint(Opening opening, RotationPlan plan, DateTimeOffset now) => NextStint(
        opening.Start, opening.End, plan.StintWeeks,
        opening.Queue.Where(e => e is { State: QueueState.Accepted, StintStart: not null, StintEnd: not null }).Select(e => (e.StintStart!.Value, e.StintEnd!.Value)),
        BusinessClock.Today(now));

    /// <summary>
    /// The next free dates on a rotation role: never before it starts or today, and after the stints already booked, unless
    /// someone left theirs early or gave it up and at least <see cref="MinGapDays"/> are free before the next one. Runs for
    /// the plan's weeks, cut short by the next booked stint or the role's end date.
    /// </summary>
    public static (DateOnly Start, DateOnly End) NextStint(
        DateOnly roleStart, DateOnly? roleEnd, int stintWeeks, IEnumerable<(DateOnly Start, DateOnly End)> booked, DateOnly today)
    {
        var start = roleStart > today ? roleStart : today;
        DateOnly? before = null;
        foreach (var stint in booked.Where(b => b.End >= start).OrderBy(b => b.Start))
        {
            if (stint.Start.DayNumber - start.DayNumber >= MinGapDays)
            {
                before = stint.Start;
                break;
            }
            if (stint.End >= start) start = stint.End.AddDays(1);
        }
        var end = start.AddDays(7 * stintWeeks - 1);
        if (before is { } next && end >= next) end = next.AddDays(-1);
        if (roleEnd is { } last && end > last) end = last < start ? start : last;
        return (start, end);
    }

    /// <summary>Everyone this role could still count on: people booked, holding an offer, waiting, or waiting to be accepted. Zero means the company has to act.</summary>
    public static int Live(Opening opening, DateTimeOffset now)
    {
        var today = BusinessClock.Today(now);
        return opening.Queue.Count(e => e.State is QueueState.Waiting or QueueState.Offered
            || (opening.Rotation is not null && e.State == QueueState.Accepted && e.StintEnd > today));
    }

    /// <summary>Opens, pauses, fills or closes an opening. Anything but open takes its offers back to waiting.</summary>
    public static Opening SetStatus(Opening opening, OpeningStatus status) => opening with
    {
        Status = status,
        Queue = status == OpeningStatus.Open
            ? opening.Queue
            : [.. opening.Queue.Select(e => e.State == QueueState.Offered ? e with { State = QueueState.Waiting, OfferedAt = null, RespondBy = null } : e)],
    };

    /// <summary>
    /// A member leaves work they said yes to. With a <paramref name="lastDay"/> on a rotation role their stint ends then;
    /// otherwise their yes becomes a no and the place is free again, which opens a filled role back up.
    /// </summary>
    public static Opening Leave(Opening opening, Guid memberId, DateOnly? lastDay) => opening with
    {
        Queue = [.. opening.Queue.Select(e => e.MemberId != memberId || e.State != QueueState.Accepted ? e
            : opening.Rotation is not null && lastDay is { } last ? e with { StintEnd = last }
            : e with { State = QueueState.Declined, StintStart = null, StintEnd = null })],
        Status = opening.Status == OpeningStatus.Filled && (lastDay is null || opening.End is null || opening.End > lastDay) ? OpeningStatus.Open : opening.Status,
    };

    /// <summary>
    /// Starts a new round of a rotation role once a stint has ended: the person who worked it goes back to the line
    /// (when they are free again), and so does everyone who said no, let the offer run out or was passed over. Someone the
    /// company turned down stays marked as passed over, so it can still change its mind.
    /// </summary>
    public static Opening EndStints(Opening opening, DateTimeOffset now)
    {
        if (opening.Rotation is null) return opening;
        var today = BusinessClock.Today(now);
        if (!opening.Queue.Any(e => e is { State: QueueState.Accepted, StintEnd: { } end } && end < today)) return opening;
        return opening with
        {
            Queue = [.. opening.Queue.Where(e => e.State is QueueState.Waiting or QueueState.Offered
                || (e.State == QueueState.Accepted && e.StintEnd >= today)
                || e.LeftLine
                || (e.State == QueueState.Skipped && TurnedDown(opening, e.MemberId)))],
        };
    }

    /// <summary>
    /// The rotation group, in turn order: people booked for a stint (soonest first), then whoever holds the offer, then
    /// the accepted people in line, up to the group size. Empty for a one-off line or a role that is not open.
    /// </summary>
    public static IReadOnlyList<QueueEntry> Group(Opening opening, DateTimeOffset now)
    {
        if (opening.Rotation is not { } plan || opening.Status != OpeningStatus.Open) return [];
        var today = BusinessClock.Today(now);
        var booked = opening.Queue.Where(e => e.State == QueueState.Accepted && e.StintEnd >= today).OrderBy(e => e.StintStart);
        var live = opening.Queue.Where(e => e.State == QueueState.Offered).Concat(opening.Queue.Where(e => e.State == QueueState.Waiting && Approved(opening, e.MemberId)));
        return [.. booked.Concat(live).Take(plan.GroupSize)];
    }

    /// <summary>
    /// The company passes on the next person: whoever holds the offer, or else the first in line (accepted, on a rotation role). They are not offered
    /// this role again this round, and the line moves on. Skipped is null when nobody is next.
    /// </summary>
    public static (Opening Opening, Guid? Skipped) Skip(Opening opening, DateTimeOffset now)
    {
        if (opening.Status != OpeningStatus.Open) return (opening, null);
        var next = opening.Queue.FirstOrDefault(e => e.State == QueueState.Offered)
            ?? opening.Queue.FirstOrDefault(e => e.State == QueueState.Waiting && Approved(opening, e.MemberId));
        if (next is null) return (opening, null);
        var queue = opening.Queue
            .Select(e => e.MemberId == next.MemberId ? e with { State = QueueState.Skipped, RespondedAt = now } : e)
            .ToList();
        return (Advance(opening with { Queue = queue }, now), next.MemberId);
    }

    /// <summary>Whether this person can be offered the role: always on a one-off line, and once the company accepts them on a rotation role.</summary>
    public static bool Approved(Opening opening, Guid memberId) =>
        opening.Rotation is null || opening.Decisions.Any(d => d.MemberId == memberId && d.Accepted);

    /// <summary>Whether the company has said this person is not for its rotation group.</summary>
    public static bool TurnedDown(Opening opening, Guid memberId) =>
        opening.Rotation is not null && opening.Decisions.Any(d => d.MemberId == memberId && !d.Accepted);

    /// <summary>
    /// The company accepts someone into a rotation role's group, or turns them down. Accepting puts them (back) in the
    /// line, in the usual order; turning them down takes them out of it for good, and any offer they hold with it.
    /// Someone with a stint booked keeps it: the caller refuses that before getting here.
    /// </summary>
    public static Opening Decide(Opening opening, Guid memberId, bool accept, DateTimeOffset now)
    {
        var queue = opening.Queue.Select(e => e.MemberId != memberId || e.State == QueueState.Accepted ? e
            : accept
                ? e.State == QueueState.Skipped ? e with { State = QueueState.Waiting, OfferedAt = null, RespondBy = null, RespondedAt = null } : e
                : e with { State = QueueState.Skipped, RespondedAt = now }).ToList();
        return Advance(opening with
        {
            Queue = queue,
            Decisions = [.. opening.Decisions.Where(d => d.MemberId != memberId), new Decision(memberId, accept, now)],
        }, now);
    }

    /// <summary>
    /// Whether the company may see this person's first name (and resume): it is choosing a rotation group, they applied
    /// to the role themselves, or it has been offered to them. Everyone else on a one-off line is "Candidate 3".
    /// </summary>
    public static bool NameShown(Opening opening, QueueEntry entry) =>
        opening.Rotation is not null || entry.OfferedAt is not null || opening.Applicants.Any(a => a.MemberId == entry.MemberId);

    /// <summary>Whether the company may open this person's resume: as their name, and after the role is filled or closed only for people who took it.</summary>
    public static bool ResumeShown(Opening opening, QueueEntry entry) =>
        NameShown(opening, entry) && (opening.Status is OpeningStatus.Open or OpeningStatus.Paused || entry.State == QueueState.Accepted);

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

    /// <summary>
    /// Where a member stands for an opening: 1 means they are next, or holding the offer. Null when they are not in line,
    /// or the company has not accepted them into the rotation group yet (<see cref="InReview"/>).
    /// </summary>
    public static int? PlaceInLine(Opening opening, Guid memberId)
    {
        if (opening.Status != OpeningStatus.Open) return null;
        var live = opening.Queue.Where(e => e.State == QueueState.Offered || (e.State == QueueState.Waiting && Approved(opening, e.MemberId))).ToList();
        var i = live.FindIndex(e => e.MemberId == memberId);
        return i == -1 ? null : i + 1;
    }

    /// <summary>
    /// The place a member is shown, and how many people it is out of. Before the company has accepted them into its
    /// rotation group it counts everyone who fits; after that, only the people the work can go to. Null when they are not in line.
    /// </summary>
    public static (int Place, int Of)? Standing(Opening opening, Guid memberId)
    {
        if (opening.Status != OpeningStatus.Open) return null;
        var live = opening.Queue.Where(e => e.State is QueueState.Offered or QueueState.Waiting).ToList();
        if (live.Find(e => e.MemberId == memberId) is not { } mine) return null;
        if (!InReview(opening, mine)) live = live.FindAll(e => !InReview(opening, e));
        return (live.IndexOf(mine) + 1, live.Count);
    }

    /// <summary>Waiting in a rotation role's line for the company to accept them or turn them down.</summary>
    public static bool InReview(Opening opening, QueueEntry entry) =>
        entry.State == QueueState.Waiting && !Approved(opening, entry.MemberId);

    public static QueueCounts Counts(Opening opening)
    {
        int Count(QueueState s) => opening.Queue.Count(e => e.State == s);
        return new QueueCounts(
            Count(QueueState.Waiting),
            Count(QueueState.Offered),
            Count(QueueState.Accepted),
            Count(QueueState.Declined) + Count(QueueState.Expired) + Count(QueueState.Skipped),
            opening.Queue.Count(e => InReview(opening, e)));
    }
}
