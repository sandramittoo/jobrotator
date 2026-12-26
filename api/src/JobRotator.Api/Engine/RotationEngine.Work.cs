using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Http;
using JobRotator.Api.Rotation;
using Microsoft.EntityFrameworkCore;

namespace JobRotator.Api.Engine;

/// <summary>What happens to work after someone has said yes to it: leaving it, ending it, and changing or closing the role.</summary>
public partial class RotationEngine
{
    /// <summary>
    /// A member leaves work they said yes to, or (<paramref name="byCompany"/>) the company ends it. Work under way finishes
    /// today and they are free from tomorrow; work that has not started is given up. <paramref name="notStarted"/> says they
    /// never came: a member can only say so on the first day, a company at any time. The next person in line is offered what is
    /// left. Returns their last day, or null when they never started. Throws <see cref="EngineError.NotFound"/> when they have
    /// no such work, and <see cref="EngineError.AlreadyAnswered"/> when it already ends today.
    /// </summary>
    public async Task<(DateOnly? LastDay, IReadOnlyList<OfferEvent> Offers)> LeaveWorkAsync(
        Guid openingId, Guid memberId, bool notStarted, CancellationToken ct, bool byCompany = false, string? reason = null)
    {
        DateOnly? lastDay = null;
        var result = await RunAsync(Lock([memberId]), [openingId], u =>
            lastDay = Release(u, openingId, memberId, notStarted, byCompany, reason), ct);
        return (lastDay, result.Offers);
    }

    /// <summary>
    /// A company ends the stint under way: its last day becomes today, and the person is free from tomorrow. When nobody is
    /// booked after them, the next person is offered at once. Throws <see cref="EngineError.NotOffered"/>
    /// when no stint is under way, and <see cref="EngineError.AlreadyAnswered"/> when it already ends today.
    /// </summary>
    public async Task<(Guid MemberId, IReadOnlyList<OfferEvent> Offers)> EndStintAsync(Guid openingId, Guid employerId, CancellationToken ct)
    {
        var today = BusinessClock.Today(clock.GetUtcNow());
        await OwnedAsync(openingId, employerId, ct);
        var holder = await db.QueueEntries.AsNoTracking()
            .Where(q => q.OpeningId == openingId && q.State == QueueState.Accepted && q.StintStart <= today && q.StintEnd >= today)
            .Select(q => (Guid?)q.MemberId).FirstOrDefaultAsync(ct) ?? throw new EngineException(EngineError.NotOffered);
        return (holder, (await LeaveWorkAsync(openingId, holder, notStarted: false, ct, byCompany: true)).Offers);
    }

    /// <summary>Ends everything a member is working on or has booked, because their account is going.</summary>
    public async Task<IReadOnlyList<OfferEvent>> LeaveEverythingAsync(Guid memberId, CancellationToken ct)
    {
        var openings = await CurrentWorkAsync(p => p.MemberId == memberId, p => p.OpeningId!.Value, ct);
        if (openings.Length == 0) return [];
        var result = await RunAsync(Lock([memberId]), openings, u =>
        {
            foreach (var id in openings) TryRelease(u, id, memberId, byCompany: false, "They have closed their account.");
        }, ct);
        return result.Offers;
    }

    /// <summary>
    /// Opens, pauses, fills or closes an opening. Anything but open takes its offers back to waiting. People who already
    /// said yes keep their work, unless <paramref name="endWork"/> ends or cancels it with the role.
    /// </summary>
    public async Task<IReadOnlyList<OfferEvent>> SetOpeningStatusAsync(Guid openingId, OpeningStatus status, CancellationToken ct, bool endWork = false)
    {
        var people = endWork ? await CurrentWorkAsync(p => p.OpeningId == openingId, p => p.MemberId, ct) : [];
        var result = await RunAsync(people.Length > 0 ? Lock(people) : NoMembers, [openingId], u =>
        {
            if (!u.Openings.ContainsKey(openingId)) throw new EngineException(EngineError.NotFound);
            foreach (var id in people) TryRelease(u, openingId, id, byCompany: true, reason: null);
            u.Openings[openingId] = Queue.SetStatus(u.Openings[openingId], status);
        }, ct);
        return result.Offers;
    }

    /// <summary>A company offers the role again to everyone whose offer ran out before they answered. Throws <see cref="EngineError.NotOffered"/> when there is nobody.</summary>
    public async Task<IReadOnlyList<OfferEvent>> OfferAgainAsync(Guid openingId, Guid employerId, CancellationToken ct)
    {
        await OwnedAsync(openingId, employerId, ct);
        var result = await RunAsync(NoMembers, [openingId], u =>
        {
            var opening = u.Openings[openingId];
            if (opening.Status != OpeningStatus.Open || !opening.Queue.Any(e => e.State == QueueState.Expired)) throw new EngineException(EngineError.NotOffered);
            // Out of the settled part, so the rebuild puts them back in their usual place if they still match.
            u.Openings[openingId] = opening with { Queue = [.. opening.Queue.Where(e => e.State != QueueState.Expired)] };
        }, ct);
        return result.Offers;
    }

    /// <summary>
    /// A member leaves a role's line and is not offered it again, in this round or a later one, unless they apply. Throws
    /// <see cref="EngineError.NotOffered"/> when they are not waiting in it.
    /// </summary>
    public async Task<IReadOnlyList<OfferEvent>> LeaveLineAsync(Guid openingId, Guid memberId, CancellationToken ct)
    {
        var result = await RunAsync(NoMembers, [openingId], u =>
        {
            if (!u.Openings.TryGetValue(openingId, out var opening) || !opening.Queue.Any(e => e.MemberId == memberId && e.State == QueueState.Waiting))
                throw new EngineException(EngineError.NotOffered);
            u.Openings[openingId] = opening with
            {
                Applicants = [.. opening.Applicants.Where(a => a.MemberId != memberId)],
                Queue = [.. opening.Queue.Select(e => e.MemberId == memberId ? e with { State = QueueState.Declined, RespondedAt = u.Now, LeftLine = true } : e)],
            };
        }, ct);
        return result.Offers;
    }

    /// <summary>
    /// A company corrects an opening. Dates people have said yes to are kept, and so is what they were promised: the pay can
    /// go up while someone is booked, but not down. The lines are rebuilt, since dates decide who is free.
    /// </summary>
    public async Task<IReadOnlyList<OfferEvent>> EditOpeningAsync(Guid openingId, Guid employerId, OpeningEdit edit, CancellationToken ct)
    {
        await OwnedAsync(openingId, employerId, ct);
        var today = BusinessClock.Today(clock.GetUtcNow());
        var result = await RunAsync(NoMembers, [openingId], u =>
        {
            var was = u.Openings[openingId];
            if (was.Status is OpeningStatus.Filled or OpeningStatus.Closed) throw new EngineException(EngineError.NotOffered);
            var working = u.Members.Values
                .SelectMany(m => m.Placements.Where(p => p.OpeningId == openingId && (p.End is null || p.End >= today)).Select(p => (Member: m, Work: p))).ToList();
            var started = u.Members.Values.Any(m => m.Placements.Any(p => p.OpeningId == openingId));

            var errors = new Dictionary<string, string>();
            if (edit.Start != was.Start && started)
                errors["start"] = "Someone has already said yes to this start date, so it cannot change.";
            if (edit.End != was.End && working.Count > 0)
            {
                if (was.Rotation is null)
                    errors["end"] = $"{First(working[0].Member)} has said yes to these dates. End their work first, or post the extra days as a new role.";
                else if (working.Max(x => x.Work.End) is { } last && edit.End < last)
                    errors["end"] = $"{First(working.First(x => x.Work.End == last).Member)} is booked until {last:MMM d, yyyy}. End the role on or after then, or end their stint first.";
            }
            if (working.Count > 0 && edit.Pay != was.Pay && !(was.Pay is { } before && edit.Pay is { } after && after.Period == before.Period && after.Amount > before.Amount))
                errors["pay.amount"] = "Someone is booked at the current pay. You can raise it now, or change it once their work ends.";
            if (errors.Count > 0) throw ApiException.Validation(errors);

            u.Openings[openingId] = was with
            {
                Title = edit.Title, Summary = edit.Summary, Requirements = edit.Requirements, Pay = edit.Pay, Start = edit.Start, End = edit.End,
            };
            var row = u.OpeningRows[openingId];
            (row.Title, row.Summary, row.Requirements, row.Start, row.End) = (edit.Title, edit.Summary, [.. edit.Requirements], edit.Start, edit.End);
            (row.PayAmount, row.PayPeriod) = (edit.Pay?.Amount, edit.Pay?.Period);
            if (edit.Pay != was.Pay)
                foreach (var (member, _) in working) u.Notices.Add(new OfferEvent(member.Id, openingId, default, NoticeKind.PayRaised));
        }, ct);
        return result.Offers;
    }

    /// <summary>
    /// Staff call off a buyout that was accepted but never paid: the member is no longer hired and goes back to their lines.
    /// Throws <see cref="EngineError.AlreadyAnswered"/> once the money has arrived, or when it was never accepted.
    /// </summary>
    public async Task<IReadOnlyList<OfferEvent>> CancelBuyoutAsync(Guid buyoutId, CancellationToken ct)
    {
        var memberId = await db.Buyouts.AsNoTracking().Where(b => b.Id == buyoutId).Select(b => (Guid?)b.MemberId).FirstOrDefaultAsync(ct)
            ?? throw new EngineException(EngineError.NotFound);
        var result = await RunAsync(Lock([memberId]), [], u =>
        {
            var row = u.Buyout;
            if (row is null || !u.Members.TryGetValue(memberId, out var member)) throw new EngineException(EngineError.NotFound);
            if (row.Status != BuyoutStatus.Accepted || row.FundedAt is not null) throw new EngineException(EngineError.AlreadyAnswered);

            var placements = member.Placements.ToList();
            var at = HiredPlacement([.. placements.Select(p => p.Hired ? p : p with { OpeningId = Guid.Empty, Employer = "" })],
                Mapping.ToDomain(row), u.EmployerNames[row.EmployerId], u.BuyoutEmployerOpenings);
            if (at >= 0)
            {
                // A placement the yes itself created goes with it; one they already had is only no longer a hire.
                if (placements[at].OpeningId == Guid.Empty && placements[at].End is null) placements.RemoveAt(at);
                else placements[at] = placements[at] with { Hired = false };
            }
            var next = member with { Placements = placements };
            if (next.Status == MemberStatus.Hired)
                next = next with { Status = Queue.WorkingOn(next, BusinessClock.Today(u.Now)) ? MemberStatus.Placed : MemberStatus.Available };
            u.Members[memberId] = next;
            db.Buyouts.Remove(row);
        }, ct, buyoutId);
        return result.Offers;
    }

    private async Task OwnedAsync(Guid openingId, Guid employerId, CancellationToken ct)
    {
        if (!await db.Openings.AsNoTracking().AnyAsync(o => o.Id == openingId && o.EmployerId == employerId, ct)) throw new EngineException(EngineError.NotFound);
    }

    /// <summary>Ids read off the work under way or still to come, before the locks: the action checks each again under them.</summary>
    private async Task<Guid[]> CurrentWorkAsync(
        System.Linq.Expressions.Expression<Func<PlacementEntity, bool>> which, System.Linq.Expressions.Expression<Func<PlacementEntity, Guid>> id, CancellationToken ct)
    {
        var today = BusinessClock.Today(clock.GetUtcNow());
        return await db.Placements.AsNoTracking().Where(which)
            .Where(p => p.OpeningId != null && !p.Hired && (p.End == null || p.End >= today)).Select(id).Distinct().ToArrayAsync(ct);
    }

    private static string First(Member member) => member.Name.Trim().Split(' ')[0];

    private static void TryRelease(Unit u, Guid openingId, Guid memberId, bool byCompany, string? reason)
    {
        try
        {
            Release(u, openingId, memberId, notStarted: false, byCompany, reason);
        }
        catch (EngineException)
        {
            // Ending today already, or gone since it was read: nothing to end.
        }
    }

    /// <summary>One person's part in one role, ended or given up, with the other side told. The member and the opening must be locked.</summary>
    private static DateOnly? Release(Unit u, Guid openingId, Guid memberId, bool notStarted, bool byCompany, string? reason)
    {
        var today = BusinessClock.Today(u.Now);
        if (!u.Openings.TryGetValue(openingId, out var opening) || !u.Members.TryGetValue(memberId, out var member) || !u.MemberRows.ContainsKey(memberId))
            throw new EngineException(EngineError.NotFound);
        var placements = member.Placements.ToList();
        var at = placements.FindLastIndex(p => p.OpeningId == openingId && !p.Hired && (p.End is null || p.End >= today));
        if (at < 0) throw new EngineException(EngineError.NotFound);
        var work = placements[at];
        DateOnly? lastDay = null;
        if (work.Start > today || (notStarted && (byCompany || work.Start == today))) placements.RemoveAt(at);
        else
        {
            if (work.End == today) throw new EngineException(EngineError.AlreadyAnswered);
            placements[at] = work with { End = today };
            lastDay = today;
        }

        var next = member with { Placements = placements };
        // Work given up on its first day had already marked them as placed.
        if (next.Status == MemberStatus.Placed && !Queue.WorkingOn(next, today)) next = next with { Status = MemberStatus.Available };
        u.Members[memberId] = next;
        u.Openings[openingId] = Queue.Leave(opening, memberId, lastDay);
        u.Notices.Add(new OfferEvent(memberId, openingId, default, byCompany ? NoticeKind.WorkEnded : NoticeKind.WorkLeft, LastDay: lastDay, Reason: reason));
        return lastDay;
    }
}
