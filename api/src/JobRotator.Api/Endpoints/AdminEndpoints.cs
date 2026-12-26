using JobRotator.Api.Auth;
using JobRotator.Api.Commands;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using JobRotator.Api.Http;
using JobRotator.Api.Rotation;
using JobRotator.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace JobRotator.Api.Endpoints;

/// <summary>
/// Staff views and actions. Everything here is admin only and may show private member data. Every change, and
/// every read of a private file, leaves an <c>audit_log</c> row with who did it.
/// </summary>
public static class AdminEndpoints
{
    private const int ActivityLimit = 30;
    private static readonly TimeSpan ProofLinkLifetime = TimeSpan.FromMinutes(5);

    public static void MapAdmin(this RouteGroupBuilder v1)
    {
        var g = v1.MapGroup("/admin").RequireAuthorization(Policies.Admin);
        g.MapGet("/overview", OverviewAsync);
        g.MapGet("/members", ListMembersAsync);
        g.MapGet("/members/{id:guid}", GetMemberAsync);
        g.MapPatch("/members/{id:guid}", SetMemberStatusAsync).Validate<AdminMemberStatusInput>();
        g.MapPost("/credentials/{id:guid}/verify", VerifyAsync).Validate<VerifyCredentialInput>();
        g.MapGet("/credentials/{id:guid}/proof", ProofAsync);
        g.MapGet("/employers", ListEmployersAsync);
        g.MapGet("/openings", ListOpeningsAsync);
        g.MapGet("/openings/{id:guid}/line", OpeningLineAsync);
        g.MapPost("/openings", PostOpeningAsync).Validate<AdminOpeningInput>();
        g.MapPatch("/openings/{id:guid}/status", SetOpeningStatusAsync).Validate<OpeningStatusInput>();
        g.MapGet("/buyouts", ListBuyoutsAsync);
        g.MapGet("/admins", ListAdminsAsync);
        g.MapPost("/admins", GrantAdminAsync).Validate<GrantAdminInput>();
        g.MapDelete("/admins/{clerkId}", RevokeAdminAsync);
    }

    /// <summary>Everyone with admin access, with the email Clerk has verified for each (null when Clerk cannot say).</summary>
    private static async Task<IResult> ListAdminsAsync(
        CurrentUser user, AppDbContext db, IClerkClient clerk, ILogger<RotationEngine> log, CancellationToken ct)
    {
        var rows = await db.Accounts.AsNoTracking().Where(a => a.Role == Role.Admin).OrderBy(a => a.CreatedAt).ToListAsync(ct);
        var admins = new List<AdminAccess>(rows.Count);
        foreach (var row in rows)
        {
            string? email = null;
            try
            {
                email = (await clerk.GetContactAsync(row.ClerkUserId, ct))?.VerifiedEmail;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "Could not read an admin's email from Clerk");
            }
            admins.Add(new AdminAccess(row.ClerkUserId, email, row.CreatedAt, row.ClerkUserId == user.ClerkId));
        }
        return Envelope.Ok(new { admins });
    }

    /// <summary>
    /// Takes admin access away. It ends at once: the API checks its own accounts table on every request. Nobody can
    /// remove themselves, so there is always at least one admin left.
    /// </summary>
    private static async Task<IResult> RevokeAdminAsync(
        string clerkId, CurrentUser user, AppDbContext db, IClerkClient clerk, TimeProvider time, ILogger<RotationEngine> log, CancellationToken ct)
    {
        if (clerkId == user.ClerkId)
            throw ApiException.Conflict("You cannot remove your own admin access. Ask another admin to do it.");
        var row = await db.Accounts.FirstOrDefaultAsync(a => a.ClerkUserId == clerkId && a.Role == Role.Admin, ct)
            ?? throw ApiException.NotFound();
        db.Accounts.Remove(row);
        db.Record(time, user.ClerkId, "admin.revoke", clerkId);
        await db.SaveChangesAsync(ct);

        // Access is already gone; the Clerk label only steers the site's menus, so a failure here is logged, not shown.
        try
        {
            await clerk.ClearRoleAsync(clerkId, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Admin access was removed but Clerk still labels the user an admin");
        }
        return Envelope.Ok(new { removed = clerkId });
    }

    /// <summary>Gives someone who has already signed up admin access. Members and employers cannot also be admins.</summary>
    private static async Task<IResult> GrantAdminAsync(
        GrantAdminInput input, CurrentUser user, AppDbContext db, IClerkClient clerk, TimeProvider time, CancellationToken ct)
    {
        var email = input.Email.Trim().ToLowerInvariant();
        var (outcome, other) = await GrantAdmin.GrantAsync(db, clerk, time, email, user.ClerkId, ct);
        return outcome switch
        {
            GrantOutcome.NoSuchUser => throw new ApiException(404, GrantAdmin.Explain(outcome, email, other)),
            GrantOutcome.HasOtherRole => throw ApiException.Conflict(GrantAdmin.Explain(outcome, email, other)),
            _ => Envelope.Ok(new { email }),
        };
    }

    private static async Task<IResult> OverviewAsync(AppDbContext db, CancellationToken ct)
    {
        var byStatus = await db.Members.AsNoTracking().GroupBy(m => m.Status).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var byBuyout = await db.Buyouts.AsNoTracking().GroupBy(b => b.Status).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var openOpenings = await db.Openings.AsNoTracking().CountAsync(o => o.Status == OpeningStatus.Open, ct);
        var offersOut = await db.QueueEntries.AsNoTracking().CountAsync(q => q.State == QueueState.Offered, ct);

        int Members(MemberStatus s) => byStatus.GetValueOrDefault(s);
        int Buyouts(BuyoutStatus s) => byBuyout.GetValueOrDefault(s);
        return Envelope.Ok(new
        {
            members = new MemberCounts(Members(MemberStatus.Available), Members(MemberStatus.Placed), Members(MemberStatus.Paused), Members(MemberStatus.Hired)),
            openOpenings,
            offersOut,
            buyouts = new BuyoutCounts(Buyouts(BuyoutStatus.Offered), Buyouts(BuyoutStatus.Accepted), Buyouts(BuyoutStatus.Declined), Buyouts(BuyoutStatus.Paid)),
            activity = await ActivityAsync(db, ct),
        });
    }

    /// <summary>
    /// The latest events from four tables, newest first. A placement is dated by the moment the member said yes
    /// (placements themselves only carry a start date); a buyout by its latest step.
    /// </summary>
    private static async Task<List<ActivityItem>> ActivityAsync(AppDbContext db, CancellationToken ct)
    {
        var joined = await db.Members.AsNoTracking().OrderByDescending(m => m.Joined).Take(ActivityLimit)
            .Select(m => new ActivityItem(m.Joined, m.Name + " joined")).ToListAsync(ct);

        var posted = await db.Openings.AsNoTracking().Where(o => o.Origin == Origin.Posted).OrderByDescending(o => o.Posted).Take(ActivityLimit)
            .Join(db.Employers, o => o.EmployerId, e => e.Id, (o, e) => new ActivityItem(o.Posted, e.Name + " posted " + o.Title)).ToListAsync(ct);

        var placed = await db.QueueEntries.AsNoTracking().Where(q => q.State == QueueState.Accepted && q.RespondedAt != null)
            .OrderByDescending(q => q.RespondedAt).Take(ActivityLimit)
            .Join(db.Members, q => q.MemberId, m => m.Id, (q, m) => new { q, m.Name })
            .Join(db.Openings, x => x.q.OpeningId, o => o.Id, (x, o) => new ActivityItem(x.q.RespondedAt!.Value, x.Name + " was placed on " + o.Title))
            .ToListAsync(ct);

        var buyouts = await db.Buyouts.AsNoTracking()
            .Join(db.Members, b => b.MemberId, m => m.Id, (b, m) => new { b, MemberName = m.Name })
            .Join(db.Employers, x => x.b.EmployerId, e => e.Id, (x, e) => new { x.b, x.MemberName, EmployerName = e.Name })
            .OrderByDescending(x => x.b.PaidAt ?? x.b.RespondedAt ?? x.b.CreatedAt).Take(ActivityLimit).ToListAsync(ct);

        return [.. joined.Concat(posted).Concat(placed)
            .Concat(buyouts.Select(x => x.b.Status switch
            {
                BuyoutStatus.Paid => new ActivityItem(x.b.PaidAt ?? x.b.CreatedAt, $"{x.EmployerName} paid the buyout for {x.MemberName}"),
                BuyoutStatus.Accepted => new ActivityItem(x.b.RespondedAt ?? x.b.CreatedAt, $"{x.MemberName} accepted a buyout from {x.EmployerName}"),
                BuyoutStatus.Declined => new ActivityItem(x.b.RespondedAt ?? x.b.CreatedAt, $"{x.MemberName} turned down a buyout from {x.EmployerName}"),
                _ => new ActivityItem(x.b.CreatedAt, $"{x.EmployerName} offered {x.MemberName} a buyout"),
            }))
            .OrderByDescending(a => a.At).Take(ActivityLimit)];
    }

    private static async Task<IResult> ListMembersAsync(AppDbContext db, string? status, string? q, CancellationToken ct)
    {
        IQueryable<MemberEntity> query = db.Members.AsNoTracking();
        if (status is { Length: > 0 })
        {
            var wanted = ParseStatus(status) ?? throw ApiException.Validation(
                new Dictionary<string, string> { ["status"] = "Choose available, placed, paused or hired." }, "That status is not one we know.");
            query = query.Where(m => m.Status == wanted);
        }
        if (q?.Trim() is { Length: > 0 } term)
        {
            var pattern = "%" + EscapeLike(term) + "%";
            query = query.Where(m =>
                EF.Functions.ILike(m.Name, pattern, "\\") || EF.Functions.ILike(m.Email, pattern, "\\")
                || m.Skills.Any(k => EF.Functions.ILike(k.Title, pattern, "\\")));
        }
        var rows = await query.Include(m => m.Skills).Include(m => m.Credentials).Include(m => m.Placements)
            .AsSplitQuery().OrderByDescending(m => m.Joined).ThenBy(m => m.Id).ToListAsync(ct);
        return Envelope.Ok(new { members = rows.Select(Mapping.ToDomain).ToList() });
    }

    /// <summary>Read the way the API writes it (<c>paused</c>); the model binder would not accept the wire names.</summary>
    private static MemberStatus? ParseStatus(string text)
    {
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<MemberStatus>(System.Text.Json.JsonSerializer.Serialize(text.Trim().ToLowerInvariant()), Json.Options);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static string EscapeLike(string text) => text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private static async Task<IResult> GetMemberAsync(Guid id, AppDbContext db, CancellationToken ct) =>
        Envelope.Ok(new { member = await LoadMemberAsync(db, id, ct) ?? throw ApiException.NotFound() });

    private static async Task<Member?> LoadMemberAsync(AppDbContext db, Guid id, CancellationToken ct)
    {
        var row = await db.Members.AsNoTracking().Include(m => m.Skills).Include(m => m.Credentials).Include(m => m.Placements)
            .AsSplitQuery().FirstOrDefaultAsync(m => m.Id == id, ct);
        return row is null ? null : Mapping.ToDomain(row);
    }

    /// <summary>
    /// Writes the audit row for an engine change that has already committed. The mail has gone first, so a failed save is
    /// logged instead of failing a request whose change is real; the row is lost only if the database is failing too.
    /// </summary>
    internal static async Task RecordAfterCommitAsync(
        AppDbContext db, TimeProvider time, ILogger log, string actor, string action, string target, CancellationToken ct)
    {
        try
        {
            db.Record(time, actor, action, target);
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Could not write the audit row {Action} for {Target}", action, target);
        }
    }

    /// <summary>Any status, including back to available from hired. It goes through the engine so offers are withdrawn or the lines re-run as needed.</summary>
    private static async Task<IResult> SetMemberStatusAsync(
        Guid id, AdminMemberStatusInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier, TimeProvider time,
        ILogger<RotationEngine> log, CancellationToken ct)
    {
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
        await RecordAfterCommitAsync(db, time, log, user.ClerkId, "member.status", $"{id}:{Wire(input.Status)}", ct);
        return Envelope.Ok(new { member = await LoadMemberAsync(db, id, ct) });
    }

    private static async Task<IResult> VerifyAsync(
        Guid id, VerifyCredentialInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier,
        TimeProvider time, ILogger<RotationEngine> log, CancellationToken ct)
    {
        var row = await db.Credentials.FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw ApiException.NotFound();
        var verified = input.Verified!.Value;
        if (verified && row.ProofKey is null) throw ApiException.Conflict("This credential has no proof file to verify.");

        row.Verified = verified;
        db.Record(time, user.ClerkId, "credential.verify", $"{id}:{(verified ? "true" : "false")}");
        await db.SaveChangesAsync(ct);

        // Same contract as a member's own credential changes: once saved, a failed re-run is logged and the worker repeats it.
        try
        {
            await notifier.SendAsync(await engine.RerunAsync(ct), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Re-running the lines after verifying a credential failed; the worker will pick it up");
        }
        return Envelope.Ok(new { credential = Mapping.ToDomain(row) });
    }

    /// <summary>A short-lived link to a member's proof file. The row is saved before the link is made, so no link exists without a record of who asked.</summary>
    private static async Task<IResult> ProofAsync(
        Guid id, CurrentUser user, AppDbContext db, IStorage storage, TimeProvider time, CancellationToken ct)
    {
        var key = await db.Credentials.AsNoTracking().Where(c => c.Id == id).Select(c => c.ProofKey).FirstOrDefaultAsync(ct)
            ?? throw ApiException.NotFound();

        db.Record(time, user.ClerkId, "proof.read", id.ToString());
        await db.SaveChangesAsync(ct);
        return Envelope.Ok(new { url = await storage.SignedGetUrlAsync(key, ProofLinkLifetime, ct) });
    }

    private static async Task<IResult> ListEmployersAsync(AppDbContext db, CancellationToken ct)
    {
        var rows = await db.Employers.AsNoTracking().OrderByDescending(e => e.Joined).ThenBy(e => e.Id).ToListAsync(ct);
        return Envelope.Ok(new { employers = rows.Select(Mapping.ToDomain).ToList() });
    }

    private static async Task<IResult> ListOpeningsAsync(AppDbContext db, CancellationToken ct)
    {
        var rows = await db.Openings.AsNoTracking().Include(o => o.QueueEntries).Include(o => o.Decisions).AsSplitQuery()
            .OrderByDescending(o => o.Posted).ThenBy(o => o.Id).ToListAsync(ct);
        var names = await db.Employers.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Name, ct);
        return Envelope.Ok(new { openings = rows.Select(r => Wrap(r, names)).ToList() });
    }

    private static async Task<IResult> OpeningLineAsync(Guid id, AppDbContext db, CancellationToken ct)
    {
        var entries = await db.QueueEntries.AsNoTracking().Where(q => q.OpeningId == id).OrderBy(q => q.Position).ToListAsync(ct);
        if (entries.Count == 0 && !await db.Openings.AsNoTracking().AnyAsync(o => o.Id == id, ct)) throw ApiException.NotFound();

        var memberIds = entries.Select(q => q.MemberId).ToArray();
        var members = await db.Members.AsNoTracking().Where(m => memberIds.Contains(m.Id))
            .Select(m => new { m.Id, m.Name, HasFile = m.ResumeKey != null, HasBuilt = m.BuiltResume != null }).ToDictionaryAsync(m => m.Id, ct);
        var decided = await db.LineDecisions.AsNoTracking().Where(d => d.OpeningId == id).ToDictionaryAsync(d => d.MemberId, d => d.Accepted, ct);
        var line = entries.Where(q => members.ContainsKey(q.MemberId))
            .Select(q => new AdminLineEntry(
                q.MemberId, members[q.MemberId].Name, q.Position, q.Tier, q.SameCity, q.State, q.OfferedAt, q.RespondBy, q.StintStart, q.StintEnd,
                decided.TryGetValue(q.MemberId, out var accepted) ? accepted : null, CandidatesEndpoints.KindOf(members[q.MemberId].HasFile, members[q.MemberId].HasBuilt)))
            .ToList();
        return Envelope.Ok(new { line });
    }

    private static async Task<IResult> PostOpeningAsync(
        AdminOpeningInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier, TimeProvider time,
        ILogger<RotationEngine> log, CancellationToken ct)
    {
        (Opening opening, IReadOnlyList<OfferEvent> offers) posted;
        await RotationEndpoints.CheckNicheAsync(db, input.Field, input.Niche, ct);
        try
        {
            posted = await engine.PostOpeningAsync(input.ToOpening().ToNewOpening(input.EmployerId!.Value), Origin.Posted, ct);
        }
        catch (EngineException e) when (e.Error == EngineError.NotFound)
        {
            throw ApiException.NotFound();
        }

        await notifier.SendAsync(posted.offers, ct);
        await RecordAfterCommitAsync(db, time, log, user.ClerkId, "opening.post", posted.opening.Id.ToString(), ct);

        var names = await db.Employers.AsNoTracking().Where(e => e.Id == posted.opening.EmployerId).ToDictionaryAsync(e => e.Id, e => e.Name, ct);
        var counts = Queue.Counts(posted.opening);
        return Envelope.Created(new { opening = OpeningSummary.From(posted.opening), counts, employerName = names.GetValueOrDefault(posted.opening.EmployerId, "") });
    }

    private static async Task<IResult> SetOpeningStatusAsync(
        Guid id, OpeningStatusInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier, TimeProvider time,
        ILogger<RotationEngine> log, CancellationToken ct)
    {
        var current = await db.Openings.AsNoTracking().Where(o => o.Id == id).Select(o => (OpeningStatus?)o.Status).FirstOrDefaultAsync(ct)
            ?? throw ApiException.NotFound();
        // The engine marks an opening filled when its spots are taken; staff do not reopen it either.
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
        await RecordAfterCommitAsync(db, time, log, user.ClerkId, "opening.status", $"{id}:{Wire(input.Status)}", ct);

        var row = await db.Openings.AsNoTracking().Include(o => o.QueueEntries).Include(o => o.Decisions).AsSplitQuery().FirstAsync(o => o.Id == id, ct);
        var names = await db.Employers.AsNoTracking().Where(e => e.Id == row.EmployerId).ToDictionaryAsync(e => e.Id, e => e.Name, ct);
        var wrapped = Wrap(row, names);
        return Envelope.Ok(new { opening = wrapped.Opening, counts = wrapped.Counts, employerName = wrapped.EmployerName });
    }

    private static async Task<IResult> ListBuyoutsAsync(AppDbContext db, CancellationToken ct) =>
        Envelope.Ok(new { buyouts = await BuyoutsEndpoints.ViewsAsync(db, db.Buyouts, ct) });

    private static AdminOpening Wrap(OpeningEntity row, Dictionary<Guid, string> employerNames)
    {
        var opening = Mapping.ToDomain(row);
        return new AdminOpening(OpeningSummary.From(opening), Queue.Counts(opening), row.EmployerId, employerNames.GetValueOrDefault(row.EmployerId, ""));
    }

    /// <summary>The name used on the wire (<c>paused</c>, not <c>Paused</c>), so audit targets read like the API.</summary>
    private static string Wire<T>(T value) where T : struct, Enum =>
        System.Text.Json.JsonSerializer.Serialize(value, Json.Options).Trim('"');
}
