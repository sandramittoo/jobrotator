using System.Data;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Rotation;
using Microsoft.EntityFrameworkCore;

namespace JobRotator.Api.Engine;

/// <summary>
/// Every action that changes a rotation line. Port of the demo store's respondToOffer, setOpeningStatus,
/// respondToBuyout, tick and rerun (src/lib/platform/store.ts), made safe for many people at once.
///
/// Each public method is one READ COMMITTED transaction:
///   0. Take the engine's transaction-scoped advisory lock (<c>pg_advisory_xact_lock(4243)</c>), so engine
///      actions run strictly one at a time across every API instance and the worker.
///   1. Lock the member rows the action changes (<c>SELECT ... FOR NO KEY UPDATE</c>, ordered by id),
///      and the buyout row being answered (<c>FOR UPDATE</c>).
///   2. Lock every open opening plus the action's target openings (<c>FOR UPDATE</c>, ordered by id).
///   3. Re-read everything after the locks, so the action sees what the previous holder committed.
///   4. Apply the action with the pure <see cref="Queue"/> functions, then re-run every open opening's line
///      against all members, exactly as the demo's <c>rerun</c> does after each change.
///   5. Save and commit, and return the offers that are new.
///
/// The advisory lock comes first and is the real serialisation point: every action re-runs every open opening,
/// so actions could never run side by side anyway, and taking it first rules out deadlocks between engine
/// actions whatever rows they touch. Every statement after it sees all that earlier holders committed, including
/// openings they posted or re-opened. (4242 is the worker's own "one worker at a time" lock; this is a different key.)
///
/// The row locks stay, ordered members first then openings, each by ascending id, to guard against writes from
/// outside the engine (profile edits, admin tools). Foreign keys add hidden locks: inserting a queue entry or
/// placement takes <c>FOR KEY SHARE</c> on the member and opening rows it points at. Member rows are therefore
/// locked <c>FOR NO KEY UPDATE</c>, which still conflicts with other updates of the member but not with those
/// key-share checks (the engine never changes a member's id), and every opening a new row points at is in the
/// locked set: an accepted offer's opening is the target, and a buyout's opening is added to it.
/// </summary>
public partial class RotationEngine(AppDbContext db, TimeProvider clock)
{
    /// <summary>Re-runs every open opening's line against the current members.</summary>
    public async Task<IReadOnlyList<OfferEvent>> RerunAsync(CancellationToken ct) =>
        (await RunAsync(NoMembers, [], _ => { }, ct)).Offers;

    /// <summary>Posts an opening; it goes live at once and the first offers go out.</summary>
    public async Task<(Opening Opening, IReadOnlyList<OfferEvent> Offers)> PostOpeningAsync(
        NewOpening input, Origin origin, CancellationToken ct)
    {
        if (!await db.Employers.AnyAsync(e => e.Id == input.EmployerId, ct)) throw new EngineException(EngineError.NotFound);
        var id = Guid.NewGuid();
        var result = await RunAsync(NoMembers, [], u =>
        {
            var opening = new Opening(
                id, input.EmployerId, input.Title, input.Field, input.Kind, input.CoverReason, input.Location,
                input.Workplace, input.Hours, input.Start, input.End, input.Pay, input.Summary, input.Requirements,
                input.RequiredCredentials, input.Spots, OpeningStatus.Open, u.Now, origin, [],
                input.Rotation, input.Niche, input.OpenToAnyone);
            var row = Mapping.ToEntity(opening);
            db.Openings.Add(row);
            u.OpeningRows[id] = row;
            u.Openings[id] = opening;
        }, ct);
        return (result.Unit.Openings[id], result.Offers);
    }

    /// <summary>
    /// A member says yes or no to an offer. Saying yes books the work and takes back their other offers whose dates
    /// overlap it. They count as placed (busy) only from the day that work starts: until then they can still be offered
    /// work on other dates.
    /// An answer after <see cref="QueueEntry.RespondBy"/> marks the offer expired, moves the line on,
    /// commits that, and then throws <see cref="EngineError.OfferEnded"/>.
    /// </summary>
    public async Task<IReadOnlyList<OfferEvent>> RespondToOfferAsync(Guid openingId, Guid memberId, bool accept, CancellationToken ct)
    {
        var lockedMembers = accept ? Lock([memberId]) : NoMembers;
        var result = await RunAsync(lockedMembers, [openingId], u =>
        {
            if (!u.Openings.TryGetValue(openingId, out var opening) || !u.Members.ContainsKey(memberId))
                throw new EngineException(EngineError.NotFound);

            var entry = opening.Queue.FirstOrDefault(e => e.MemberId == memberId);
            if (entry is null || entry.State == QueueState.Waiting) throw new EngineException(EngineError.NotOffered);
            // The worker already ran out this member's offer: the same "ended" answer as a late reply, with nothing left to commit.
            if (entry.State == QueueState.Expired) throw new EngineException(EngineError.OfferEnded);
            if (entry.State != QueueState.Offered) throw new EngineException(EngineError.AlreadyAnswered);
            // Offered on an opening that has since filled, paused or closed.
            if (opening.Status != OpeningStatus.Open) throw new EngineException(EngineError.NotOffered);
            if (entry.RespondBy < u.Now)
            {
                // The re-run expires it and offers the next person; the error is raised after the commit.
                u.ErrorAfterCommit = EngineError.OfferEnded;
                return;
            }

            u.Openings[openingId] = Queue.Respond(opening, memberId, accept, u.Now);
            if (!accept) return;

            var member = u.Members[memberId];
            // A rotation stint has its own dates; a one-off placement runs for the opening's.
            var booked = u.Openings[openingId].Queue.First(e => e.MemberId == memberId);
            var placement = new Placement(
                Guid.NewGuid(), openingId, opening.Title, u.EmployerNames[opening.EmployerId],
                booked.StintStart ?? opening.Start, booked.StintStart is null ? opening.End : booked.StintEnd,
                Reference: false, Hired: false);
            WithdrawOffers(u, memberId, except: openingId, clashingWith: (placement.Start, placement.End));
            u.Members[memberId] = member with
            {
                // Work that starts later leaves them free until then; the worker marks them placed on the day.
                Status = placement.Start <= BusinessClock.Today(u.Now) ? MemberStatus.Placed : member.Status,
                LastPlaced = u.Now,
                Placements = [.. member.Placements, placement],
            };
        }, ct);
        return result.Offers;
    }

    /// <summary>
    /// A member applies to one role, which puts them in its line even outside their niche or usual kinds of work, as
    /// long as they meet its hard requirements. Applying never moves them ahead of anyone who has waited longer.
    /// </summary>
    public async Task<IReadOnlyList<OfferEvent>> ApplyAsync(Guid openingId, Guid memberId, CancellationToken ct)
    {
        var result = await RunAsync(NoMembers, [openingId], u =>
        {
            if (!u.Openings.TryGetValue(openingId, out var opening) || !u.Members.TryGetValue(memberId, out var member))
                throw new EngineException(EngineError.NotFound);
            if (Eligibility.Applied(member, opening)) return;
            if (!Eligibility.CanApply(member, opening)) throw new EngineException(EngineError.CannotApply);
            u.Openings[openingId] = opening with
            {
                Applicants = [.. opening.Applicants, new Application(memberId, u.Now)],
                // Back in a line they had left.
                Queue = [.. opening.Queue.Where(e => e.MemberId != memberId || !e.LeftLine)],
            };
        }, ct);
        return result.Offers;
    }

    /// <summary>Takes an application back. Someone who only matched by applying leaves the line, unless they already hold an offer or a stint.</summary>
    public async Task<IReadOnlyList<OfferEvent>> WithdrawApplicationAsync(Guid openingId, Guid memberId, CancellationToken ct)
    {
        var result = await RunAsync(NoMembers, [openingId], u =>
        {
            if (!u.Openings.TryGetValue(openingId, out var opening)) throw new EngineException(EngineError.NotFound);
            u.Openings[openingId] = opening with { Applicants = [.. opening.Applicants.Where(a => a.MemberId != memberId)] };
        }, ct);
        return result.Offers;
    }

    /// <summary>
    /// The employer passes on the next person in line, with a reason that is kept for admins. Returns who was passed
    /// over. Throws <see cref="EngineError.NotFound"/> unless the opening is the employer's, and
    /// <see cref="EngineError.NotOffered"/> when nobody is next.
    /// </summary>
    public async Task<(Guid Skipped, IReadOnlyList<OfferEvent> Offers)> PassAsync(Guid openingId, Guid employerId, string reason, CancellationToken ct)
    {
        Guid skipped = default;
        var result = await RunAsync(NoMembers, [openingId], u =>
        {
            if (!u.Openings.TryGetValue(openingId, out var opening) || opening.EmployerId != employerId) throw new EngineException(EngineError.NotFound);
            var (next, who) = Queue.Skip(opening, u.Now);
            skipped = who ?? throw new EngineException(EngineError.NotOffered);
            u.Openings[openingId] = next;
            db.Passes.Add(new PassEntity { Id = Guid.NewGuid(), OpeningId = openingId, EmployerId = employerId, MemberId = skipped, Reason = reason, At = u.Now });
        }, ct);
        return (skipped, result.Offers);
    }

    /// <summary>
    /// The company accepts someone into a rotation role's group, or turns them down with a reason that is kept for admins,
    /// as passes are. Give <paramref name="employerId"/> to insist the opening is that employer's; null is staff acting for
    /// the company. Repeating the same answer changes nothing. Throws <see cref="EngineError.NotFound"/> when the opening
    /// or the person in its line is missing, <see cref="EngineError.NothingToDecide"/> when the role is not an open
    /// rotation role, and <see cref="EngineError.AlreadyAnswered"/> when turning down someone who has a stint booked.
    /// </summary>
    public async Task<IReadOnlyList<OfferEvent>> DecideAsync(
        Guid openingId, Guid? employerId, Guid memberId, bool accept, string? reason, CancellationToken ct)
    {
        var result = await RunAsync(NoMembers, [openingId], u =>
        {
            if (!u.Openings.TryGetValue(openingId, out var opening) || (employerId is { } owner && opening.EmployerId != owner))
                throw new EngineException(EngineError.NotFound);
            if (opening.Rotation is null || opening.Status is not (OpeningStatus.Open or OpeningStatus.Paused))
                throw new EngineException(EngineError.NothingToDecide);
            var entry = opening.Queue.FirstOrDefault(e => e.MemberId == memberId) ?? throw new EngineException(EngineError.NotFound);
            if (accept ? Queue.Approved(opening, memberId) && entry.State != QueueState.Skipped : Queue.TurnedDown(opening, memberId)) return;
            if (!accept && entry.State == QueueState.Accepted && entry.StintEnd >= BusinessClock.Today(u.Now))
                throw new EngineException(EngineError.AlreadyAnswered);

            u.Openings[openingId] = Queue.Decide(opening, memberId, accept, u.Now);
            if (!accept)
                db.Passes.Add(new PassEntity
                {
                    Id = Guid.NewGuid(), OpeningId = openingId, EmployerId = opening.EmployerId, MemberId = memberId, Reason = reason ?? "", At = u.Now,
                });
        }, ct);
        return result.Offers;
    }

    /// <summary>
    /// Changes a member's status. Pausing or hiring passes their outstanding offers on at once. A placed member who
    /// says they are available again is saying their placement is over, so it ends: yesterday when it started before
    /// today (free at once), or today when it only started today (free from tomorrow, as when a company ends a stint).
    /// </summary>
    public async Task<IReadOnlyList<OfferEvent>> SetMemberStatusAsync(Guid memberId, MemberStatus status, CancellationToken ct)
    {
        var on = BusinessClock.Today(clock.GetUtcNow());
        // The roles they are working now, whatever their status, so ending the work ends their part in those lines too.
        var working = status == MemberStatus.Available
            ? await db.Placements.AsNoTracking().Where(p => p.MemberId == memberId && p.OpeningId != null && p.Start <= on && (p.End == null || p.End >= on))
                .Select(p => p.OpeningId!.Value).Distinct().ToArrayAsync(ct)
            : [];
        var result = await RunAsync(Lock([memberId]), working, u =>
        {
            if (!u.Members.TryGetValue(memberId, out var member)) throw new EngineException(EngineError.NotFound);
            if (status is MemberStatus.Paused or MemberStatus.Hired) WithdrawOffers(u, memberId);
            var next = member with { Status = status };
            if (member.Status == MemberStatus.Placed && status == MemberStatus.Available)
            {
                var today = BusinessClock.Today(u.Now);
                next = next with
                {
                    Placements = [.. member.Placements.Select(p => Queue.Overlaps(p.Start, p.End, today, today)
                        ? p with { End = p.Start < today ? today.AddDays(-1) : today }
                        : p)],
                };
                foreach (var was in member.Placements.Where(p => !p.Hired && Queue.Overlaps(p.Start, p.End, today, today)))
                    if (u.Openings.TryGetValue(was.OpeningId, out var opening))
                    {
                        var lastDay = was.Start < today ? today.AddDays(-1) : today;
                        u.Openings[opening.Id] = Queue.Leave(opening, memberId, lastDay);
                        u.Notices.Add(new OfferEvent(memberId, opening.Id, default, NoticeKind.WorkLeft, LastDay: lastDay));
                    }
                // Work that started today still runs to the end of today.
                if (Queue.WorkingOn(next, today)) next = next with { Status = MemberStatus.Placed };
            }
            u.Members[memberId] = next;
        }, ct);
        return result.Offers;
    }

    /// <summary>
    /// A member accepts or declines an employer's buyout. Accepting means they are hired permanently:
    /// they leave every line and their open offers pass on.
    /// </summary>
    public async Task<IReadOnlyList<OfferEvent>> RespondToBuyoutAsync(Guid buyoutId, Guid memberId, bool accept, CancellationToken ct)
    {
        var working = accept ? await CurrentWorkAsync(p => p.MemberId == memberId, p => p.OpeningId!.Value, ct) : [];
        var result = await RunAsync(Lock([memberId]), working, u =>
        {
            // Read FOR UPDATE inside the engine transaction (see RunAsync), so two answers cannot both see it as offered.
            var row = u.Buyout;
            if (row is null || row.MemberId != memberId || !u.Members.TryGetValue(memberId, out var member))
                throw new EngineException(EngineError.NotFound);
            var buyout = Mapping.ToDomain(row);
            if (buyout.Status != BuyoutStatus.Offered) throw new EngineException(EngineError.AlreadyAnswered);
            // Someone hired through another employer's buyout cannot be hired a second time.
            if (accept && member.Status == MemberStatus.Hired) throw new EngineException(EngineError.AlreadyHired);

            Mapping.Apply(buyout with
            {
                Status = accept ? BuyoutStatus.Accepted : BuyoutStatus.Declined,
                RespondedAt = u.Now,
            }, row);
            if (!accept) return;

            // Hired, so every other buyout still waiting on them is closed.
            foreach (var other in u.OtherOfferedBuyouts)
            {
                other.Status = BuyoutStatus.Declined;
                other.RespondedAt = u.Now;
            }

            var employer = u.EmployerNames[buyout.EmployerId];
            var placements = member.Placements.ToList();
            var at = HiredPlacement(placements, buyout, employer, u.BuyoutEmployerOpenings);
            if (at >= 0)
                placements[at] = placements[at] with { Hired = true };
            else
                placements.Add(new Placement(
                    Guid.NewGuid(), buyout.OpeningId ?? Guid.Empty, buyout.Role, employer, BusinessClock.Today(u.Now), null,
                    Reference: false, Hired: true));
            WithdrawOffers(u, memberId);
            u.Members[memberId] = member with { Status = MemberStatus.Hired, Placements = placements };
            // Work with other companies ends with it, and they are told.
            foreach (var id in working.Where(id => !u.BuyoutEmployerOpenings.Contains(id)))
                TryRelease(u, id, memberId, byCompany: false, "They have been hired permanently somewhere else.");
        }, ct, buyoutId);
        return result.Offers;
    }

    /// <summary>
    /// Which placement a buyout hires, latest first: the one at the buyout's own opening; else one at any opening of the
    /// buying employer; else, for placements with no opening, one whose employer name matches (the last resort, as names
    /// are not unique). -1 means none, and the caller adds a new open-ended placement.
    /// </summary>
    private static int HiredPlacement(List<Placement> placements, Buyout buyout, string employerName, HashSet<Guid> employerOpenings)
    {
        if (buyout.OpeningId is { } opening)
        {
            var own = placements.FindLastIndex(p => p.OpeningId == opening);
            if (own >= 0) return own;
        }
        var byEmployer = placements.FindLastIndex(p => p.OpeningId != Guid.Empty && employerOpenings.Contains(p.OpeningId));
        return byEmployer >= 0 ? byEmployer : placements.FindLastIndex(p => p.OpeningId == Guid.Empty && p.Employer == employerName);
    }

    /// <summary>
    /// The worker's run: marks members placed on the day work they said yes to starts, frees placed members once no
    /// placement covers today (Toronto), closes roles whose end date has passed, expires offers nobody answered in time, and offers the next people in line.
    /// </summary>
    public async Task<TickReport> TickAsync(CancellationToken ct)
    {
        var freed = 0;
        var day = BusinessClock.Today(clock.GetUtcNow());
        // Placed members, and available members whose booked work has started.
        var due = new MemberLock(set => set.FromSql($"""
            SELECT * FROM members m
            WHERE m.status = 'placed'
               OR (m.status = 'available' AND EXISTS (
                   SELECT 1 FROM placements p
                   WHERE p.member_id = m.id AND p.start <= {day} AND (p."end" IS NULL OR p."end" >= {day})))
            ORDER BY m.id FOR NO KEY UPDATE
            """));
        // Every open role is locked anyway; paused ones that are over are named here.
        var over = await db.Openings.AsNoTracking().Where(o => o.Status == OpeningStatus.Paused && o.End < day).Select(o => o.Id).ToArrayAsync(ct);
        var result = await RunAsync(due, over, u =>
        {
            var today = BusinessClock.Today(u.Now);
            foreach (var opening in u.Openings.Values.Where(o => o.Status is OpeningStatus.Open or OpeningStatus.Paused && o.End < today).ToList())
            {
                u.Openings[opening.Id] = Queue.SetStatus(opening, OpeningStatus.Closed);
                u.Notices.Add(new OfferEvent(Guid.Empty, opening.Id, default, NoticeKind.Finished));
            }
            foreach (var id in u.MemberRows.Keys)
            {
                var member = u.Members[id];
                var working = Queue.WorkingOn(member, today);
                if (member.Status == MemberStatus.Available && working)
                    u.Members[id] = member with { Status = MemberStatus.Placed };
                else if (member.Status == MemberStatus.Placed && !working)
                {
                    u.Members[id] = member with { Status = MemberStatus.Available };
                    freed++;
                }
            }
        }, ct);
        return new TickReport(result.Expired, freed, result.Offers);
    }

    // ---------- the transaction ----------

    /// <summary>Advisory lock key for engine actions. Distinct from the worker's single-instance lock, 4242.</summary>
    private const long EngineLockKey = 4243;

    /// <summary>Which member rows an action locks, as a <c>FOR NO KEY UPDATE</c> query ordered by id.</summary>
    private sealed record MemberLock(Func<DbSet<MemberEntity>, IQueryable<MemberEntity>>? Query);

    private static readonly MemberLock NoMembers = new(Query: null);

    private static MemberLock Lock(Guid[] ids) =>
        new(set => set.FromSql($"SELECT * FROM members WHERE id = ANY({ids}) ORDER BY id FOR NO KEY UPDATE"));

    /// <summary>The locked state one action works on.</summary>
    private sealed class Unit(DateTimeOffset now)
    {
        public DateTimeOffset Now { get; } = now;
        /// <summary>Every member, as records; the action replaces the ones it changes (which must be locked).</summary>
        public Dictionary<Guid, Member> Members { get; } = [];
        public Dictionary<Guid, MemberEntity> MemberRows { get; } = [];
        /// <summary>Every locked opening, as records; the action replaces the ones it changes.</summary>
        public Dictionary<Guid, Opening> Openings { get; } = [];
        public Dictionary<Guid, OpeningEntity> OpeningRows { get; } = [];
        public Dictionary<Guid, string> EmployerNames { get; } = [];
        public BuyoutEntity? Buyout { get; set; }
        /// <summary>Every opening the buyout's employer has posted, to match a member's placements to that employer.</summary>
        public HashSet<Guid> BuyoutEmployerOpenings { get; } = [];
        /// <summary>The same member's other buyouts that are still waiting for an answer (locked).</summary>
        public List<BuyoutEntity> OtherOfferedBuyouts { get; } = [];
        public EngineError? ErrorAfterCommit { get; set; }
        /// <summary>Things people should hear about that cannot be read off the lines before and after.</summary>
        public List<OfferEvent> Notices { get; } = [];
    }

    private sealed record Outcome(Unit Unit, IReadOnlyList<OfferEvent> Offers, int Expired);

    private async Task<Outcome> RunAsync(MemberLock members, Guid[] targetOpenings, Action<Unit> action, CancellationToken ct, Guid? buyoutId = null)
    {
        // Rows tracked by an earlier call would shadow what the locks let us re-read.
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        // 0. One engine action at a time, before any row lock.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({EngineLockKey})", ct);
        var u = new Unit(clock.GetUtcNow());

        // 1. Members first, by id.
        if (members.Query is { } lockMembers)
        {
            foreach (var row in await lockMembers(db.Members).ToListAsync(ct)) u.MemberRows[row.Id] = row;
            var ids = u.MemberRows.Keys.ToArray();
            await db.MemberSkills.Where(s => ids.Contains(s.MemberId)).LoadAsync(ct);
            await db.Credentials.Where(c => ids.Contains(c.MemberId)).LoadAsync(ct);
            await db.Placements.Where(p => ids.Contains(p.MemberId)).LoadAsync(ct);
        }
        if (buyoutId is { } bid)
        {
            // Locked, so an answer and anything else writing this buyout (such as marking it paid) never interleave.
            u.Buyout = await db.Buyouts.FromSql($"SELECT * FROM buyouts WHERE id = {bid} FOR UPDATE").SingleOrDefaultAsync(ct);
            if (u.Buyout is { } locked)
            {
                u.OtherOfferedBuyouts.AddRange(await db.Buyouts.FromSql(
                    $"SELECT * FROM buyouts WHERE member_id = {locked.MemberId} AND status = 'offered' AND id <> {bid} ORDER BY id FOR UPDATE").ToListAsync(ct));
                u.BuyoutEmployerOpenings.UnionWith(await db.Openings.AsNoTracking()
                    .Where(o => o.EmployerId == locked.EmployerId).Select(o => o.Id).ToListAsync(ct));
            }
            // Accepting may write a placement pointing at the buyout's opening; lock it with the others.
            if (u.Buyout?.OpeningId is { } buyoutOpening) targetOpenings = [.. targetOpenings, buyoutOpening];
        }

        // 2. Then openings, by id: every open one, plus the targets whatever their status.
        var openingRows = await db.Openings
            .FromSql($"SELECT * FROM openings WHERE status = 'open' OR id = ANY({targetOpenings}) ORDER BY id FOR UPDATE")
            .ToListAsync(ct);
        var openingIds = openingRows.Select(o => o.Id).ToArray();
        await db.QueueEntries.Where(q => openingIds.Contains(q.OpeningId)).LoadAsync(ct);
        await db.RoleApplications.Where(a => openingIds.Contains(a.OpeningId)).LoadAsync(ct);
        await db.LineDecisions.Where(d => openingIds.Contains(d.OpeningId)).LoadAsync(ct);

        // 3. Everything else is read after the locks, so it includes whatever the last holder committed.
        var everyone = await db.Members.AsNoTracking()
            .Include(m => m.Skills).Include(m => m.Credentials).Include(m => m.Placements)
            .AsSplitQuery().ToListAsync(ct);
        foreach (var m in everyone) u.Members[m.Id] = Mapping.ToDomain(m);
        foreach (var (id, row) in u.MemberRows) u.Members[id] = Mapping.ToDomain(row);
        foreach (var row in openingRows)
        {
            u.OpeningRows[row.Id] = row;
            u.Openings[row.Id] = Mapping.ToDomain(row);
        }
        var employerIds = openingRows.Select(o => o.EmployerId).Append(u.Buyout?.EmployerId ?? Guid.Empty).Distinct().ToArray();
        foreach (var e in await db.Employers.AsNoTracking().Where(e => employerIds.Contains(e.Id)).Select(e => new { e.Id, e.Name }).ToListAsync(ct))
            u.EmployerNames[e.Id] = e.Name;
        var before = u.Openings.Values
            .SelectMany(o => o.Queue.Select(e => (o.Id, e.MemberId, e.State)))
            .ToDictionary(x => (x.Id, x.MemberId), x => x.State);
        var groupsBefore = u.Openings.Values.ToDictionary(o => o.Id, o => Queue.Group(o, u.Now).Select(e => e.MemberId).ToHashSet());
        var reviewsBefore = u.Openings.Values.ToDictionary(o => o.Id, o => Queue.Counts(o).ToReview);
        var livesBefore = u.Openings.Values.Where(o => o.Status == OpeningStatus.Open).ToDictionary(o => o.Id, o => Queue.Live(o, u.Now));
        var lastPlacedBefore = u.Members.ToDictionary(x => x.Key, x => x.Value.LastPlaced);

        // 4. The action, then the demo's rerun over every open opening. Offers held by anyone no longer
        // available (for example a status written outside the engine) are passed on first.
        action(u);
        foreach (var (id, opening) in u.Openings.Where(x => x.Value.Status == OpeningStatus.Open).ToList())
        {
            foreach (var holder in opening.Queue.Where(e => e.State == QueueState.Offered).Select(e => e.MemberId).ToList())
            {
                if (u.Members.TryGetValue(holder, out var m) && m.Status == MemberStatus.Available) continue;
                u.Openings[id] = Queue.WithdrawOffers(u.Openings[id], holder, u.Now);
            }
        }
        var pool = u.Members.Values.ToList();
        foreach (var (id, opening) in u.Openings.Where(x => x.Value.Status == OpeningStatus.Open).ToList())
        {
            // A finished stint starts a new round of a rotation role before the line is rebuilt.
            var round = Queue.EndStints(opening, u.Now);
            u.Openings[id] = Queue.Advance(round with { Queue = Queue.Build(round, pool, u.Now) }, u.Now);
        }

        // 5. Write back, commit, report.
        foreach (var (id, row) in u.MemberRows) Mapping.Apply(u.Members[id], row);
        foreach (var (id, row) in u.OpeningRows) Mapping.Apply(u.Openings[id], row);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var offers = new List<OfferEvent>();
        var expired = 0;
        foreach (var opening in u.Openings.Values.OrderBy(o => o.Id))
        {
            foreach (var e in opening.Queue)
            {
                var was = before.TryGetValue((opening.Id, e.MemberId), out var s) ? s : (QueueState?)null;
                if (e.State == QueueState.Offered && was != QueueState.Offered)
                    offers.Add(new OfferEvent(e.MemberId, opening.Id, e.RespondBy!.Value));
                if (e.State == QueueState.Expired && was == QueueState.Offered) expired++;
                if (e.State == QueueState.Accepted && was == QueueState.Offered) offers.Add(new OfferEvent(e.MemberId, opening.Id, default, NoticeKind.Booked));
            }
            // The company hears when its line runs out with the work still to fill. Whoever just left is told about on its own.
            if (opening.Status == OpeningStatus.Open && livesBefore.GetValueOrDefault(opening.Id) > 0 && Queue.Live(opening, u.Now) == 0
                && !u.Notices.Any(n => n.OpeningId == opening.Id))
                offers.Add(new OfferEvent(Guid.Empty, opening.Id, default, NoticeKind.RanDry));
            if (opening.Rotation is not null) offers.AddRange(RotationNotices(u, opening, before, groupsBefore.GetValueOrDefault(opening.Id) ?? [], lastPlacedBefore, offers));
            // The company hears once when its list to review goes from empty to not, so a busy line is one email, not many.
            // A role posted just now is not in reviewsBefore: whoever posted it is looking at the list.
            if (opening.Status == OpeningStatus.Open && reviewsBefore.TryGetValue(opening.Id, out var reviews) && reviews == 0
                && Queue.Counts(opening).ToReview is > 0 and var waiting)
                offers.Add(new OfferEvent(Guid.Empty, opening.Id, default, NoticeKind.ToReview, Of: waiting));
        }

        offers.AddRange(u.Notices);
        if (u.ErrorAfterCommit is { } error) throw new EngineException(error, offers);
        return new Outcome(u, offers, expired);
    }

    /// <summary>
    /// Who joined the rotation group, who left it, and who is back in the line after working a stint here. Someone with a
    /// new offer is told about that instead, and someone back from a stint gets that email rather than a second one about the group.
    /// </summary>
    private static IEnumerable<OfferEvent> RotationNotices(
        Unit u, Opening opening, Dictionary<(Guid, Guid), QueueState> before, HashSet<Guid> groupBefore,
        Dictionary<Guid, DateTimeOffset?> lastPlacedBefore, List<OfferEvent> offers)
    {
        var offered = offers.Where(o => o.OpeningId == opening.Id && o.Kind == NoticeKind.Offer).Select(o => o.MemberId).ToHashSet();
        var group = Queue.Group(opening, u.Now);
        // Back in line: waiting now, and before this run either out of the line or holding the stint that just ended.
        foreach (var e in opening.Queue.Where(e => e.State == QueueState.Waiting
            && (!before.TryGetValue((opening.Id, e.MemberId), out var was) || was == QueueState.Accepted)))
        {
            if (u.Members.TryGetValue(e.MemberId, out var m) && m.Placements.LastOrDefault()?.OpeningId == opening.Id && !offered.Contains(e.MemberId))
            {
                offered.Add(e.MemberId);
                yield return new OfferEvent(e.MemberId, opening.Id, default, NoticeKind.BackInLine);
            }
        }
        for (var i = 0; i < group.Count; i++)
        {
            var id = group[i].MemberId;
            if (!groupBefore.Contains(id) && !offered.Contains(id) && group[i].State == QueueState.Waiting)
                yield return new OfferEvent(id, opening.Id, default, NoticeKind.InGroup, i + 1, group.Count);
        }
        if (opening.Status != OpeningStatus.Open) yield break;
        // Out of the group without an answer of their own: they were waiting in it and now wait further back, or are out
        // of the line while other work they said yes to runs. A no, a pass or a paused account is not told this way.
        var today = BusinessClock.Today(u.Now);
        foreach (var id in groupBefore)
        {
            if (group.Any(e => e.MemberId == id) || offered.Contains(id)) continue;
            if (!before.TryGetValue((opening.Id, id), out var was) || was != QueueState.Waiting) continue;
            if (!u.Members.TryGetValue(id, out var m) || m.Status is not (MemberStatus.Available or MemberStatus.Placed)) continue;
            Guid? because = null;
            if (lastPlacedBefore.TryGetValue(id, out var placedBefore) && placedBefore != m.LastPlaced && m.Placements.Count > 0)
                because = m.Placements[^1].OpeningId;
            else if (m.Placements.FirstOrDefault(p => p.OpeningId != opening.Id && Queue.Overlaps(p.Start, p.End, today, today)) is { } working)
                because = working.OpeningId;
            var stillWaiting = opening.Queue.Any(e => e.MemberId == id && e.State == QueueState.Waiting);
            if (stillWaiting || because is not null)
                yield return new OfferEvent(id, opening.Id, default, NoticeKind.LeftGroup, Because: because);
        }
    }

    /// <summary>
    /// Takes back the offers the member holds (the same as them declining), except on one opening. With
    /// <paramref name="clashingWith"/>, only offers for work whose dates overlap those dates.
    /// </summary>
    private static void WithdrawOffers(Unit u, Guid memberId, Guid? except = null, (DateOnly Start, DateOnly? End)? clashingWith = null)
    {
        foreach (var (id, opening) in u.Openings.ToList())
        {
            if (id == except || !opening.Queue.Any(e => e.MemberId == memberId && e.State == QueueState.Offered)) continue;
            if (clashingWith is { } busy)
            {
                var (from, to) = Queue.WorkDates(opening, u.Now);
                if (!Queue.Overlaps(busy.Start, busy.End, from, to)) continue;
            }
            u.Openings[id] = Queue.WithdrawOffers(opening, memberId, u.Now);
        }
    }
}
