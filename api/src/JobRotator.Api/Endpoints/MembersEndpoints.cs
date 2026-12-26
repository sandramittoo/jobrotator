using JobRotator.Api.Auth;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using JobRotator.Api.Http;
using JobRotator.Api.Rotation;
using JobRotator.Api.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace JobRotator.Api.Endpoints;

public static class MembersEndpoints
{
    private const string EmailIndex = "ix_members_email_lower";

    public static void MapMembers(this RouteGroupBuilder v1)
    {
        // Any signed-in person may join once; the role policies cannot apply until the account exists.
        v1.MapPost("/members", JoinAsync).RequireAuthorization().Validate<NewMemberInput>();

        var me = v1.MapGroup("/me/member").RequireAuthorization(Policies.Member).RequireRateLimiting(RateLimiting.UserWrites);
        me.MapGet("", GetAsync);
        me.MapPatch("", PatchAsync).Validate<MemberPatchInput>();
        me.MapPost("/status", SetStatusAsync).Validate<MemberStatusInput>();
    }

    private static async Task<IResult> JoinAsync(
        NewMemberInput input, CurrentUser user, AppDbContext db, RotationEngine engine, IClerkClient clerk,
        OfferNotifier notifier, TimeProvider time, ILogger<RotationEngine> log, CancellationToken ct)
    {
        // Read straight from the table, not through CurrentUser, which caches the answer for the request.
        var clerkId = user.ClerkId;
        var existing = await db.Accounts.AsNoTracking().Where(a => a.ClerkUserId == clerkId).Select(a => (Role?)a.Role).FirstOrDefaultAsync(ct);
        if (existing is not null) throw ExistingAccount(existing.Value);

        // The email comes from Clerk, never from the body: anyone could type someone else's address there.
        var contact = await ContactAsync(clerk, clerkId, log, ct);
        var email = contact.VerifiedEmail
            ?? throw ApiException.BadRequest("Confirm your email address first: Clerk sent you a code when you signed up.");
        // A number Clerk has already confirmed (someone who signed up with their phone) counts straight away.
        var e164 = PhoneNumbers.ToE164(input.Phone);
        var confirmed = e164 is not null && contact.VerifiedPhones.Contains(e164);

        var id = Guid.NewGuid();
        var member = new MemberEntity
        {
            Id = id,
            Name = input.Name.Trim(),
            Email = email,
            Phone = input.Phone.Trim(),
            PhoneE164 = confirmed ? e164 : null,
            PhoneVerifiedAt = confirmed ? time.GetUtcNow() : null,
            Location = input.Location,
            AnyLocation = input.AnyLocation,
            Headline = input.Headline.Trim(),
            About = input.About.Trim(),
            Kinds = [.. input.Kinds],
            Hours = input.Hours,
            AvailableFrom = input.AvailableFrom,
            Groups = [.. input.Groups],
            ReferredBy = input.ReferredBy.Trim(),
            Plan = input.Plan,
            Status = MemberStatus.Available,
            Joined = time.GetUtcNow(),
            Skills = [.. input.Skills.Select((s, rank) => new MemberSkillEntity { MemberId = id, Rank = rank, Field = s.Field, Title = s.Title.Trim(), Years = s.Years })],
        };

        // The profile and Clerk's role go in together: if Clerk cannot be told, nothing is kept and the person can retry.
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            db.Members.Add(member);
            db.Accounts.Add(new AccountEntity { ClerkUserId = clerkId, Role = Role.Member, MemberId = id });
            try
            {
                await db.SaveChangesAsync(ct);
                await db.SaveUserAsync(clerkId, contact, input.Name, time.GetUtcNow(), ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
            {
                throw pg.ConstraintName switch
                {
                    EmailIndex => ApiException.Conflict("Someone has already joined with that email address."),
                    TrustEndpoints.PhoneIndex => TrustEndpoints.DuplicatePhone(),
                    _ => ApiException.Conflict("You have already joined as a member."),
                };
            }

            try
            {
                await clerk.SetRoleAsync(clerkId, Role.Member, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Could not set the member role in Clerk for a new member");
                throw ApiException.Upstream("We could not finish setting up your account. Please try again.");
            }
            await tx.CommitAsync(ct);
        }

        await RerunAndNotifyAsync(engine, notifier, log, ct);
        return Envelope.Created(new { member = await LoadAsync(db, id, ct) });
    }

    private static async Task<IResult> GetAsync(CurrentUser user, AppDbContext db, TimeProvider time, CancellationToken ct)
    {
        var id = await user.MemberIdAsync();
        var (lines, stints) = await LinesAsync(db, time, id, ct);
        return Envelope.Ok(new { member = await LoadAsync(db, id, ct), lines, stints, work = await WorkAsync(db, time, id, ct) });
    }

    private static async Task<IResult> PatchAsync(
        MemberPatchInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier,
        IStripeGateway stripe, StripeWebhookProcessor processor, ILogger<RotationEngine> log, CancellationToken ct)
    {
        var id = await user.MemberIdAsync();
        var row = await db.Members.Include(m => m.Skills).FirstOrDefaultAsync(m => m.Id == id, ct) ?? throw ApiException.NotFound();

        // First, and before anything on the row changes: recording what Stripe answers saves, and must save only that.
        if (input.Plan is { } plan && plan != row.Plan) await PaymentsEndpoints.PlanChangingAsync(id, plan, db, stripe, processor, log, ct);

        row.Name = input.Name?.Trim() ?? row.Name;
        if (input.Phone is not null && PhoneNumbers.ToE164(input.Phone) != row.PhoneE164)
        {
            // A different number has to be confirmed by text again before the member is offered work.
            row.PhoneE164 = null;
            row.PhoneVerifiedAt = null;
        }
        row.Phone = input.Phone?.Trim() ?? row.Phone;
        row.Location = input.Location ?? row.Location;
        row.AnyLocation = input.AnyLocation ?? row.AnyLocation;
        row.Headline = input.Headline?.Trim() ?? row.Headline;
        row.About = input.About?.Trim() ?? row.About;
        row.Kinds = input.Kinds is null ? row.Kinds : [.. input.Kinds];
        row.Hours = input.Hours ?? row.Hours;
        row.AvailableFrom = input.AvailableFrom ?? row.AvailableFrom;
        row.Groups = input.Groups is null ? row.Groups : [.. input.Groups];
        row.ReferredBy = input.ReferredBy?.Trim() ?? row.ReferredBy;
        row.Plan = input.Plan ?? row.Plan;
        if (input.Skills is not null) ReplaceSkills(row, input.Skills);

        await db.SaveChangesAsync(ct);

        // Skills, location, hours and the rest decide which lines a member belongs in.
        await RerunAndNotifyAsync(engine, notifier, log, ct);
        return Envelope.Ok(new { member = await LoadAsync(db, id, ct) });
    }

    private static async Task<IResult> SetStatusAsync(
        MemberStatusInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier, CancellationToken ct)
    {
        var id = await user.MemberIdAsync();
        var current = await db.Members.AsNoTracking().Where(m => m.Id == id).Select(m => (MemberStatus?)m.Status).FirstOrDefaultAsync(ct)
            ?? throw ApiException.NotFound();
        // Members set available or paused. A placement ends by itself on its end date, and a member on one may also say it is over
        // (one with no end date never ends by itself). Coming back from hired is an admin action.
        if (current == MemberStatus.Hired)
            throw ApiException.Conflict("You were hired permanently, so your status is locked. Contact us if you want to come back to the lines.");

        IReadOnlyList<OfferEvent> offers;
        try
        {
            offers = await engine.SetMemberStatusAsync(id, input.Status, ct);
        }
        catch (EngineException e) when (e.Error == EngineError.NotFound)
        {
            throw ApiException.NotFound();
        }
        await notifier.SendAsync(offers, ct);
        return Envelope.Ok(new { member = await LoadAsync(db, id, ct) });
    }

    /// <summary>What Clerk has verified for the caller. A failure to reach Clerk is a 502 the person can retry.</summary>
    internal static async Task<ClerkContact> ContactAsync(IClerkClient clerk, string clerkId, ILogger log, CancellationToken ct)
    {
        try
        {
            return await clerk.GetContactAsync(clerkId, ct) ?? throw ApiException.Unauthorized();
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or ApiException))
        {
            log.LogError(ex, "Could not read a user's verified contact details from Clerk");
            throw ApiException.Upstream("We could not finish setting up your account. Please try again.");
        }
    }

    private static ApiException ExistingAccount(Role role) => role == Role.Member
        ? ApiException.Conflict("You have already joined as a member.")
        : ApiException.Conflict("This sign-in already belongs to an employer or admin account, so it cannot also join as a member.");

    private static void ReplaceSkills(MemberEntity row, IReadOnlyList<Skill> skills)
    {
        for (var rank = 0; rank < skills.Count; rank++)
        {
            var skill = skills[rank];
            var existing = row.Skills.FirstOrDefault(s => s.Rank == rank);
            if (existing is null)
            {
                row.Skills.Add(new MemberSkillEntity { MemberId = row.Id, Rank = rank, Field = skill.Field, Title = skill.Title.Trim(), Years = skill.Years });
                continue;
            }
            existing.Field = skill.Field;
            existing.Title = skill.Title.Trim();
            existing.Years = skill.Years;
        }
        foreach (var extra in row.Skills.Where(s => s.Rank >= skills.Count).ToList()) row.Skills.Remove(extra);
    }

    /// <summary>The engine re-runs every line; whatever it offers is emailed once the change is saved. A failure here is logged, not raised: the worker's next run does the same re-run.</summary>
    internal static async Task RerunAndNotifyAsync(RotationEngine engine, OfferNotifier notifier, ILogger log, CancellationToken ct)
    {
        try
        {
            await notifier.SendAsync(await engine.RerunAsync(ct), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Re-running the lines after a profile change failed; the worker will pick it up");
        }
    }

    internal static async Task<Member> LoadAsync(AppDbContext db, Guid id, CancellationToken ct) =>
        Mapping.ToDomain(await db.Members.AsNoTracking()
            .Include(m => m.Skills).Include(m => m.Credentials).Include(m => m.Placements)
            .AsSplitQuery().FirstAsync(m => m.Id == id, ct));

    /// <summary>What they are working on now and have booked, soonest first.</summary>
    private static async Task<List<MemberWork>> WorkAsync(AppDbContext db, TimeProvider time, Guid memberId, CancellationToken ct)
    {
        var today = BusinessClock.Today(time.GetUtcNow());
        var rows = await db.Placements.AsNoTracking()
            .Where(p => p.MemberId == memberId && !p.Hired && (p.End == null || p.End >= today))
            .Join(db.Openings, p => p.OpeningId, o => o.Id, (p, o) => new { p, o })
            .Join(db.Employers, x => x.o.EmployerId, e => e.Id, (x, e) => new { x.p, x.o, e.Contact, e.Email })
            .OrderBy(x => x.p.Start).ToListAsync(ct);
        return [.. rows.Select(x => new MemberWork(
            x.o.Id, x.p.Title, x.p.EmployerName, x.p.Start, x.p.End, x.o.StintWeeks is not null, x.o.Location, x.o.Workplace,
            x.o.PayAmount is { } amount && x.o.PayPeriod is { } period ? new Pay(amount, period) : null, x.Contact, x.Email))];
    }

    /// <summary>The lines the member is waiting in (with their turn when in a rotation group), and the stints they have booked.</summary>
    private static async Task<(List<MemberLine> Lines, List<MemberStint> Stints)> LinesAsync(AppDbContext db, TimeProvider time, Guid memberId, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var today = BusinessClock.Today(now);
        var openings = (await db.Openings.AsNoTracking()
            .Where(o => o.QueueEntries.Any(q => q.MemberId == memberId
                && (o.Status == OpeningStatus.Open || (q.State == QueueState.Accepted && q.StintEnd >= today))))
            .Include(o => o.QueueEntries).Include(o => o.Decisions).AsSplitQuery().ToListAsync(ct)).Select(Mapping.ToDomain).ToList();
        var employerIds = openings.Select(o => o.EmployerId).Distinct().ToArray();
        var names = await db.Employers.AsNoTracking().Where(e => employerIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Name, ct);

        MemberTurn? TurnIn(Opening o)
        {
            var group = Queue.Group(o, now);
            var i = group.ToList().FindIndex(e => e.MemberId == memberId);
            return i < 0 ? null : new MemberTurn(i + 1, group.Count, o.Rotation!.StintWeeks);
        }

        List<MemberLine> lines = [.. openings
            .Select(o => (Opening: o, Standing: Queue.Standing(o, memberId),
                InReview: o.Status == OpeningStatus.Open && o.Queue.Any(e => e.MemberId == memberId && Queue.InReview(o, e))))
            .Where(x => x.Standing is not null)
            .OrderBy(x => x.InReview).ThenBy(x => x.Standing!.Value.Place).ThenBy(x => x.Opening.Title)
            .Select(x => new MemberLine(
                x.Opening.Id, x.Opening.Title, names.GetValueOrDefault(x.Opening.EmployerId, ""), x.Standing!.Value.Place, x.Standing.Value.Of,
                x.Opening.Queue.First(e => e.MemberId == memberId).State, TurnIn(x.Opening), x.InReview))];
        List<MemberStint> stints = [.. openings
            .SelectMany(o => o.Queue.Where(e => e.MemberId == memberId && e.State == QueueState.Accepted && e.StintEnd >= today)
                .Select(e => new MemberStint(o.Id, o.Title, names.GetValueOrDefault(o.EmployerId, ""), e.StintStart!.Value, e.StintEnd!.Value)))
            .OrderBy(s => s.Start)];
        return (lines, stints);
    }
}
