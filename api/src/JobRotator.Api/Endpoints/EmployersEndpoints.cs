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

public static class EmployersEndpoints
{
    private const string EmailIndex = "ix_employers_email_lower";

    public static void MapEmployers(this RouteGroupBuilder v1)
    {
        // Any signed-in person may register once; the role policies cannot apply until the account exists.
        v1.MapPost("/employers", RegisterAsync).RequireAuthorization().Validate<NewEmployerInput>();

        var me = v1.MapGroup("/me").RequireAuthorization(Policies.Employer).RequireRateLimiting(RateLimiting.UserWrites);
        me.MapGet("/employer", GetAsync);
        me.MapPatch("/employer", PatchAsync).Validate<EmployerPatchInput>();
        me.MapGet("/openings", ListOpeningsAsync);
        me.MapPost("/openings", PostOpeningAsync).Validate<NewOpeningInput>();
        me.MapPatch("/openings/{id:guid}/status", SetStatusAsync).Validate<OpeningStatusInput>();
        me.MapGet("/openings/{id:guid}/line", LineAsync);
        me.MapGet("/activity", ActivityAsync);
        me.MapGet("/placed", PlacedAsync);
    }

    private static async Task<IResult> RegisterAsync(
        NewEmployerInput input, CurrentUser user, AppDbContext db, IClerkClient clerk, TimeProvider time,
        ILogger<RotationEngine> log, CancellationToken ct)
    {
        // Read straight from the table, not through CurrentUser, which caches the answer for the request.
        var clerkId = user.ClerkId;
        var existing = await db.Accounts.AsNoTracking().Where(a => a.ClerkUserId == clerkId).Select(a => (Role?)a.Role).FirstOrDefaultAsync(ct);
        if (existing is not null)
            throw existing == Role.Employer
                ? ApiException.Conflict("You have already registered as an employer.")
                : ApiException.Conflict("This sign-in already belongs to a member or admin account, so it cannot also register as an employer.");

        // The email comes from Clerk, never from the body, so nobody can register as hr@a-real-company.com without owning it.
        var contact = await MembersEndpoints.ContactAsync(clerk, clerkId, log, ct);
        var email = contact.VerifiedEmail
            ?? throw ApiException.BadRequest("Confirm your email address first: Clerk sent you a code when you signed up.");

        var id = Guid.NewGuid();
        var employer = new EmployerEntity
        {
            Id = id,
            Name = input.Name.Trim(),
            Contact = input.Contact.Trim(),
            Email = email,
            Location = input.Location,
            Joined = time.GetUtcNow(),
        };

        // The profile and Clerk's role go in together: if Clerk cannot be told, nothing is kept and the person can retry.
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            db.Employers.Add(employer);
            db.Accounts.Add(new AccountEntity { ClerkUserId = clerkId, Role = Role.Employer, EmployerId = id });
            try
            {
                await db.SaveChangesAsync(ct);
                await db.SaveUserAsync(clerkId, contact, input.Contact, time.GetUtcNow(), ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
            {
                throw pg.ConstraintName == EmailIndex
                    ? ApiException.Conflict("Someone has already registered with that email address.")
                    : ApiException.Conflict("You have already registered as an employer.");
            }

            try
            {
                await clerk.SetRoleAsync(clerkId, Role.Employer, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Could not set the employer role in Clerk for a new employer");
                throw ApiException.Upstream("We could not finish setting up your account. Please try again.");
            }
            await tx.CommitAsync(ct);
        }

        return Envelope.Created(new { employer = await LoadEmployerAsync(db, id, ct) });
    }

    private static async Task<IResult> GetAsync(CurrentUser user, AppDbContext db, CancellationToken ct) =>
        Envelope.Ok(new { employer = await LoadEmployerAsync(db, await user.EmployerIdAsync(), ct) });

    private static async Task<IResult> PatchAsync(EmployerPatchInput input, CurrentUser user, AppDbContext db, CancellationToken ct)
    {
        var id = await user.EmployerIdAsync();
        var row = await db.Employers.FirstOrDefaultAsync(e => e.Id == id, ct) ?? throw ApiException.NotFound();
        row.Name = input.Name?.Trim() ?? row.Name;
        row.Contact = input.Contact?.Trim() ?? row.Contact;
        row.Location = input.Location ?? row.Location;
        await db.SaveChangesAsync(ct);
        return Envelope.Ok(new { employer = Mapping.ToDomain(row) });
    }

    private static async Task<IResult> ListOpeningsAsync(CurrentUser user, AppDbContext db, CancellationToken ct)
    {
        var employerId = await user.EmployerIdAsync();
        var rows = await db.Openings.AsNoTracking().Where(o => o.EmployerId == employerId)
            .Include(o => o.QueueEntries).Include(o => o.Decisions).AsSplitQuery().OrderByDescending(o => o.Posted).ToListAsync(ct);
        var ids = rows.Select(r => r.Id.ToString()).ToArray();
        var applied = await db.Applications.AsNoTracking().Where(a => ids.Contains(a.JobId))
            .GroupBy(a => a.JobId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        return Envelope.Ok(new
        {
            openings = rows.Select(r => Wrap(Mapping.ToDomain(r)) with { Applications = applied.GetValueOrDefault(r.Id.ToString()), FeaturedUntil = r.FeaturedUntil }).ToList(),
        });
    }

    private static async Task<IResult> PostOpeningAsync(
        NewOpeningInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier, CancellationToken ct)
    {
        var employerId = await user.EmployerIdAsync();
        await RotationEndpoints.CheckNicheAsync(db, input.Field, input.Niche, ct);
        var (opening, offers) = await engine.PostOpeningAsync(input.ToNewOpening(employerId), Origin.Posted, ct);
        await notifier.SendAsync(offers, ct);
        return Envelope.Created(Wrap(opening));
    }

    private static async Task<IResult> SetStatusAsync(
        Guid id, OpeningStatusInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier, CancellationToken ct)
    {
        var employerId = await user.EmployerIdAsync();
        var current = await db.Openings.AsNoTracking().Where(o => o.Id == id && o.EmployerId == employerId)
            .Select(o => (OpeningStatus?)o.Status).FirstOrDefaultAsync(ct) ?? throw ApiException.NotFound();
        // The engine marks an opening filled when its spots are taken; it is not the employer's to reopen.
        if (current == OpeningStatus.Filled) throw ApiException.Conflict("This opening is filled, so its status cannot change.");

        IReadOnlyList<OfferEvent> offers;
        try
        {
            offers = await engine.SetOpeningStatusAsync(id, input.Status, ct);
        }
        catch (EngineException e) when (e.Error == EngineError.NotFound)
        {
            throw ApiException.NotFound();
        }
        await notifier.SendAsync(offers, ct);

        var row = await db.Openings.AsNoTracking().Include(o => o.QueueEntries).Include(o => o.Decisions).AsSplitQuery().FirstAsync(o => o.Id == id, ct);
        return Envelope.Ok(Wrap(Mapping.ToDomain(row)));
    }

    private static async Task<IResult> LineAsync(Guid id, CurrentUser user, AppDbContext db, CancellationToken ct)
    {
        var employerId = await user.EmployerIdAsync();
        var row = await db.Openings.AsNoTracking().Where(o => o.Id == id && o.EmployerId == employerId)
            .Include(o => o.QueueEntries).Include(o => o.Decisions).Include(o => o.Applications).AsSplitQuery().FirstOrDefaultAsync(ct) ?? throw ApiException.NotFound();

        var opening = Mapping.ToDomain(row);
        var memberIds = row.QueueEntries.Select(q => q.MemberId).ToArray();
        // Only the name, skills and whether there is a resume are read: nothing else about a member is loaded, let alone returned.
        var members = await db.Members.AsNoTracking().Where(m => memberIds.Contains(m.Id))
            .Select(m => new { m.Id, m.Name, HasFile = m.ResumeKey != null, HasBuilt = m.BuiltResume != null, Skills = m.Skills.OrderBy(s => s.Rank).Select(s => new Skill(s.Field, s.Title, s.Years)).ToList() })
            .ToDictionaryAsync(m => m.Id, ct);

        // The privacy promise is kept here, not only in the page: a name leaves the API only when Queue.NameShown says so.
        var line = opening.Queue
            .Where(q => members.ContainsKey(q.MemberId))
            .Select(q =>
            {
                var shown = Queue.NameShown(opening, q);
                var member = members[q.MemberId];
                return new LineEntry(
                    shown ? FirstName(member.Name) : null,
                    member.Skills, q.Tier, q.SameCity, q.State, q.OfferedAt, q.RespondBy, q.StintStart, q.StintEnd,
                    shown ? q.MemberId : null,
                    opening.Decisions.FirstOrDefault(d => d.MemberId == q.MemberId)?.Accepted,
                    opening.Applicants.Any(a => a.MemberId == q.MemberId),
                    Queue.ResumeShown(opening, q) ? CandidatesEndpoints.KindOf(member.HasFile, member.HasBuilt) : null);
            })
            .ToList();
        return Envelope.Ok(new { line });
    }

    /// <summary>What the rotation has done on this employer's openings, from the queue and opening rows, plus the next offer due.</summary>
    private static async Task<IResult> ActivityAsync(CurrentUser user, AppDbContext db, CancellationToken ct)
    {
        var employerId = await user.EmployerIdAsync();
        var rows = await db.Openings.AsNoTracking().Where(o => o.EmployerId == employerId)
            .Include(o => o.QueueEntries).Include(o => o.Decisions).AsSplitQuery().ToListAsync(ct);
        // Everyone here has been offered the work or belongs to a rotation line, so the company may know their first name.
        var named = rows.SelectMany(o => o.QueueEntries.Where(q => q.OfferedAt != null || o.GroupSize != null)).Select(q => q.MemberId).Distinct().ToArray();
        var firstNames = (await db.Members.AsNoTracking().Where(m => named.Contains(m.Id)).Select(m => new { m.Id, m.Name }).ToListAsync(ct))
            .ToDictionary(m => m.Id, m => FirstName(m.Name));

        var events = new List<EmployerEvent>();
        NextOffer? next = null;
        foreach (var o in rows)
        {
            var line = o.QueueEntries.OrderBy(q => q.Position).ToList();
            events.Add(new EmployerEvent("posted", o.Posted, o.Id, o.Title, null, null, line.Count));
            for (var i = 0; i < line.Count; i++)
            {
                var q = line[i];
                var candidate = i + 1;
                var name = q.OfferedAt != null || o.GroupSize != null ? firstNames.GetValueOrDefault(q.MemberId) : null;
                if (q.OfferedAt is { } offered) events.Add(new EmployerEvent("offered", offered, o.Id, o.Title, candidate, name, null));
                if (q.RespondedAt is { } answered)
                {
                    var kind = q.State switch
                    {
                        QueueState.Accepted => "accepted", QueueState.Declined => "declined", QueueState.Expired => "expired", QueueState.Skipped => "skipped", _ => null,
                    };
                    if (kind is not null)
                        events.Add(new EmployerEvent(kind, answered, o.Id, o.Title, candidate, name, null));
                }
                if (o.Status == OpeningStatus.Open && q.State == QueueState.Offered && q.RespondBy is { } due && (next is null || due < next.RespondBy))
                    next = new NextOffer(o.Id, o.Title, candidate, line.Count(x => x.State is QueueState.Waiting or QueueState.Offered), due, name);
            }
            // The opening has no filled timestamp: it filled when its last yes came in.
            if (o.Status == OpeningStatus.Filled && line.Where(q => q.State == QueueState.Accepted && q.RespondedAt != null).Select(q => q.RespondedAt).Max() is { } filled)
                events.Add(new EmployerEvent("filled", filled, o.Id, o.Title, null, null, null));
        }
        return Envelope.Ok(new EmployerActivity([.. events.OrderByDescending(e => e.At).Take(60)], next));
    }

    private static async Task<IResult> PlacedAsync(CurrentUser user, AppDbContext db, CancellationToken ct)
    {
        var employerId = await user.EmployerIdAsync();
        var placed = await db.Placements.AsNoTracking()
            .Where(p => p.OpeningId != null && db.Openings.Any(o => o.Id == p.OpeningId && o.EmployerId == employerId))
            .Join(db.Members, p => p.MemberId, m => m.Id, (p, m) => new { p, m.Name })
            .OrderByDescending(x => x.p.Start).ToListAsync(ct);
        return Envelope.Ok(new { placed = placed.Select(x => new PlacedPerson(x.p.MemberId, FirstName(x.Name), x.p.Title, x.p.Start, x.p.End)).ToList() });
    }

    /// <summary>Everything before the first space; employers never see a surname.</summary>
    internal static string FirstName(string name)
    {
        var trimmed = name.Trim();
        var space = trimmed.IndexOf(' ');
        return space < 0 ? trimmed : trimmed[..space];
    }

    private static OpeningWithCounts Wrap(Opening o) => new(OpeningSummary.From(o), Queue.Counts(o));

    private static async Task<Employer> LoadEmployerAsync(AppDbContext db, Guid id, CancellationToken ct) =>
        Mapping.ToDomain(await db.Employers.AsNoTracking().FirstAsync(e => e.Id == id, ct));
}
