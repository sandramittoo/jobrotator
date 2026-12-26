using JobRotator.Api.Auth;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using JobRotator.Api.Http;
using JobRotator.Api.Rotation;
using JobRotator.Api.Services;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace JobRotator.Api.Endpoints;

/// <summary>An admin adding a niche to a field.</summary>
public record NewNicheInput(Category Field, string Name);

public sealed class NewNicheValidator : AbstractValidator<NewNicheInput>
{
    public NewNicheValidator()
    {
        RuleFor(x => x.Field).IsInEnum().WithMessage("Choose a field.");
        RuleFor(x => x.Name).Must(v => v is not null && v.Trim().Length is >= 3 and <= 60).WithMessage("Name the niche in 3 to 60 characters.");
    }
}

/// <summary>
/// Rotation groups, niches and applying (docs/superpowers/specs/2026-12-19-rotation-groups-design.md): members apply to
/// roles and leave work early, employers pass on the next person with a reason or end a stint early, and admins add niches and read passes.
/// Choosing who joins a group, and resumes, are in <see cref="CandidatesEndpoints"/>.
/// </summary>
public static class RotationEndpoints
{
    public static void MapRotation(this RouteGroupBuilder v1)
    {
        v1.MapGet("/niches", NichesAsync);

        var member = v1.MapGroup("/me/member").RequireAuthorization(Policies.Member).RequireRateLimiting(RateLimiting.UserWrites);
        member.MapGet("/roles", RolesAsync);
        member.MapPost("/applications/{openingId:guid}", ApplyAsync);
        member.MapDelete("/applications/{openingId:guid}", WithdrawAsync);
        member.MapPost("/work/{openingId:guid}/leave", LeaveWorkAsync).Validate<LeaveWorkInput>();
        member.MapPost("/lines/{openingId:guid}/leave", LeaveLineAsync);

        var employer = v1.MapGroup("/me/openings/{id:guid}").RequireAuthorization(Policies.Employer).RequireRateLimiting(RateLimiting.UserWrites);
        employer.MapPost("/pass", PassAsync).Validate<PassInput>();
        employer.MapPost("/end-stint", EndStintAsync);
        employer.MapPost("/people/{memberId:guid}/end", EndWorkAsync);
        employer.MapPost("/offer-again", OfferAgainAsync);

        var admin = v1.MapGroup("/admin").RequireAuthorization(Policies.Admin);
        admin.MapGet("/passes", ListPassesAsync);
        admin.MapPost("/niches", AddNicheAsync).Validate<NewNicheInput>();
    }

    /// <summary>Every field's niches: the fixed list first, then the ones admins added, by name.</summary>
    public static async Task<List<FieldNiches>> AllNichesAsync(AppDbContext db, CancellationToken ct)
    {
        var added = await db.Niches.AsNoTracking().OrderBy(n => n.Name).ToListAsync(ct);
        return [.. Enum.GetValues<Category>().Select(f => new FieldNiches(f,
            [.. Niches.Defaults[f], .. added.Where(n => n.Field == f).Select(n => n.Name)]))];
    }

    /// <summary>Refuses a niche that is not on the field's list (400 on <c>niche</c>). No niche is always fine.</summary>
    public static async Task CheckNicheAsync(AppDbContext db, Category field, string? niche, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(niche)) return;
        var want = niche.Trim();
        var known = Niches.Defaults[field].Any(n => string.Equals(n, want, StringComparison.OrdinalIgnoreCase))
            || await db.Niches.AsNoTracking().AnyAsync(n => n.Field == field && n.Name.ToLower() == want.ToLower(), ct);
        if (!known) throw ApiException.Validation(new Dictionary<string, string> { ["niche"] = "Choose a niche from the list." });
    }

    private static async Task<IResult> NichesAsync(AppDbContext db, CancellationToken ct) =>
        Envelope.Ok(new { niches = await AllNichesAsync(db, ct) });

    /// <summary>Open roles the member can apply to, and the ones they have applied to, newest first.</summary>
    private static async Task<IResult> RolesAsync(CurrentUser user, AppDbContext db, CancellationToken ct)
    {
        var id = await user.MemberIdAsync();
        var row = await db.Members.AsNoTracking().Include(m => m.Skills).Include(m => m.Credentials).Include(m => m.Placements)
            .AsSplitQuery().FirstOrDefaultAsync(m => m.Id == id, ct) ?? throw ApiException.NotFound();
        var member = Mapping.ToDomain(row);
        var openings = (await db.Openings.AsNoTracking().Where(o => o.Status == OpeningStatus.Open)
            .Include(o => o.QueueEntries).Include(o => o.Decisions).Include(o => o.Applications).AsSplitQuery()
            .OrderByDescending(o => o.Posted).ToListAsync(ct)).Select(Mapping.ToDomain).ToList();
        var employerIds = openings.Select(o => o.EmployerId).Distinct().ToArray();
        var names = await db.Employers.AsNoTracking().Where(e => employerIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Name, ct);

        var roles = openings
            .Select(o => (Opening: o, Applied: Eligibility.Applied(member, o)))
            .Where(x => x.Applied || Eligibility.CanApply(member, x.Opening))
            .Take(30)
            .Select(x => new RoleToApply(OpeningSummary.From(x.Opening), names.GetValueOrDefault(x.Opening.EmployerId, ""), x.Applied,
                x.Opening.Queue.Any(e => e.MemberId == id), x.Opening.Queue.Any(e => e.MemberId == id && Queue.InReview(x.Opening, e)),
                x.Opening.Queue.Count(e => e.State is QueueState.Offered or QueueState.Waiting)))
            .ToList();
        return Envelope.Ok(new { roles });
    }

    private static async Task<IResult> ApplyAsync(
        Guid openingId, CurrentUser user, RotationEngine engine, OfferNotifier notifier, CancellationToken ct)
    {
        var id = await user.MemberIdAsync();
        IReadOnlyList<OfferEvent> offers;
        try
        {
            offers = await engine.ApplyAsync(openingId, id, ct);
        }
        catch (EngineException e) when (e.Error == EngineError.NotFound)
        {
            throw ApiException.NotFound();
        }
        catch (EngineException e) when (e.Error == EngineError.CannotApply)
        {
            throw ApiException.Conflict(
                "You are already in this line, or the role needs something your profile does not show yet: a certificate, the hours, the location or the start date.");
        }
        await notifier.SendAsync(offers, ct);
        return Envelope.Ok(new { applied = openingId });
    }

    private static async Task<IResult> WithdrawAsync(
        Guid openingId, CurrentUser user, RotationEngine engine, OfferNotifier notifier, CancellationToken ct)
    {
        var id = await user.MemberIdAsync();
        IReadOnlyList<OfferEvent> offers;
        try
        {
            offers = await engine.WithdrawApplicationAsync(openingId, id, ct);
        }
        catch (EngineException e) when (e.Error == EngineError.NotFound)
        {
            throw ApiException.NotFound();
        }
        await notifier.SendAsync(offers, ct);
        return Envelope.Ok(new { withdrawn = openingId });
    }

    /// <summary>A member ends work early or gives it up before it starts. The next person is offered it and the company is told.</summary>
    private static async Task<IResult> LeaveWorkAsync(
        Guid openingId, LeaveWorkInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier, TimeProvider time,
        ILogger<RotationEngine> log, CancellationToken ct)
    {
        var id = await user.MemberIdAsync();
        DateOnly? lastDay;
        IReadOnlyList<OfferEvent> offers;
        try
        {
            (lastDay, offers) = await engine.LeaveWorkAsync(openingId, id, input.NotStarted, ct, reason: input.Reason?.Trim());
        }
        catch (EngineException e) when (e.Error == EngineError.NotFound)
        {
            throw ApiException.NotFound();
        }
        catch (EngineException e) when (e.Error == EngineError.AlreadyAnswered)
        {
            throw ApiException.Conflict("Your last day here is already today.");
        }
        await notifier.SendAsync(offers, ct);
        await AdminEndpoints.RecordAfterCommitAsync(db, time, log, user.ClerkId, "work.leave", openingId.ToString(), ct);
        return Envelope.Ok(new { lastDay });
    }

    /// <summary>A member does not want this role: out of its line, and not offered it again unless they apply.</summary>
    private static async Task<IResult> LeaveLineAsync(
        Guid openingId, CurrentUser user, RotationEngine engine, OfferNotifier notifier, CancellationToken ct)
    {
        try
        {
            await notifier.SendAsync(await engine.LeaveLineAsync(openingId, await user.MemberIdAsync(), ct), ct);
        }
        catch (EngineException e) when (e.Error == EngineError.NotOffered)
        {
            throw ApiException.Conflict("You are not waiting in this line any more. Reload to see where you stand.");
        }
        return Envelope.Ok(new { left = openingId });
    }

    /// <summary>A company ends one person's work today, cancels it before it starts, or says they never came. The person is told and the next in line is offered it.</summary>
    private static async Task<IResult> EndWorkAsync(
        Guid id, Guid memberId, EndWorkInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier, TimeProvider time,
        ILogger<RotationEngine> log, CancellationToken ct)
    {
        await CandidatesEndpoints.OwnOpeningAsync(id, user, db, ct);
        try
        {
            var (_, offers) = await engine.LeaveWorkAsync(id, memberId, input.NotStarted, ct, byCompany: true);
            await notifier.SendAsync(offers, ct);
        }
        catch (EngineException e) when (e.Error == EngineError.NotFound)
        {
            throw ApiException.NotFound();
        }
        catch (EngineException e) when (e.Error == EngineError.AlreadyAnswered)
        {
            throw ApiException.Conflict("Their last day is already today.");
        }
        await AdminEndpoints.RecordAfterCommitAsync(db, time, log, user.ClerkId, input.NotStarted ? "opening.person.noshow" : "opening.person.end", $"{id}:{memberId}", ct);
        return Envelope.Ok(await WrapAsync(db, id, ct));
    }

    private static async Task<IResult> OfferAgainAsync(
        Guid id, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier, CancellationToken ct)
    {
        try
        {
            await notifier.SendAsync(await engine.OfferAgainAsync(id, await user.EmployerIdAsync(), ct), ct);
        }
        catch (EngineException e) when (e.Error == EngineError.NotFound)
        {
            throw ApiException.NotFound();
        }
        catch (EngineException e) when (e.Error == EngineError.NotOffered)
        {
            throw ApiException.Conflict("Nobody has missed this offer, or the role is not open.");
        }
        return Envelope.Ok(await WrapAsync(db, id, ct));
    }

    private static async Task<IResult> PassAsync(
        Guid id, PassInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier, TimeProvider time,
        ILogger<RotationEngine> log, CancellationToken ct)
    {
        var employerId = await user.EmployerIdAsync();
        IReadOnlyList<OfferEvent> offers;
        try
        {
            (_, offers) = await engine.PassAsync(id, employerId, input.Reason.Trim(), ct);
        }
        catch (EngineException e) when (e.Error == EngineError.NotFound)
        {
            throw ApiException.NotFound();
        }
        catch (EngineException e) when (e.Error == EngineError.NotOffered)
        {
            throw ApiException.Conflict("Nobody is next in line to pass on.");
        }
        await notifier.SendAsync(offers, ct);
        await AdminEndpoints.RecordAfterCommitAsync(db, time, log, user.ClerkId, "opening.pass", id.ToString(), ct);
        return Envelope.Ok(await WrapAsync(db, id, ct));
    }

    private static async Task<IResult> EndStintAsync(
        Guid id, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier, TimeProvider time,
        ILogger<RotationEngine> log, CancellationToken ct)
    {
        var employerId = await user.EmployerIdAsync();
        IReadOnlyList<OfferEvent> offers;
        try
        {
            (_, offers) = await engine.EndStintAsync(id, employerId, ct);
        }
        catch (EngineException e) when (e.Error == EngineError.NotFound)
        {
            throw ApiException.NotFound();
        }
        catch (EngineException e) when (e.Error == EngineError.NotOffered)
        {
            throw ApiException.Conflict("No stint is under way on this role.");
        }
        catch (EngineException e) when (e.Error == EngineError.AlreadyAnswered)
        {
            throw ApiException.Conflict("This stint already ends today.");
        }
        await notifier.SendAsync(offers, ct);
        await AdminEndpoints.RecordAfterCommitAsync(db, time, log, user.ClerkId, "opening.stint.end", id.ToString(), ct);
        return Envelope.Ok(await WrapAsync(db, id, ct));
    }

    /// <summary>The latest passes, newest first, with who was passed over and the groups they belong to.</summary>
    private static async Task<IResult> ListPassesAsync(AppDbContext db, CancellationToken ct)
    {
        var passes = await (from p in db.Passes.AsNoTracking()
                            join o in db.Openings.AsNoTracking() on p.OpeningId equals o.Id
                            join e in db.Employers.AsNoTracking() on p.EmployerId equals e.Id
                            join m in db.Members.AsNoTracking() on p.MemberId equals m.Id
                            orderby p.At descending
                            select new { p.Id, p.At, p.OpeningId, o.Title, Employer = e.Name, p.MemberId, m.Name, m.Groups, p.Reason })
            .Take(200).ToListAsync(ct);
        return Envelope.Ok(new
        {
            passes = passes.Select(p => new PassView(p.Id, p.At, p.OpeningId, p.Title, p.Employer, p.MemberId, p.Name, [.. p.Groups], p.Reason)).ToList(),
        });
    }

    private static async Task<IResult> AddNicheAsync(
        NewNicheInput input, CurrentUser user, AppDbContext db, TimeProvider time, CancellationToken ct)
    {
        var name = input.Name.Trim();
        var exists = Niches.Defaults[input.Field].Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase))
            || await db.Niches.AnyAsync(n => n.Field == input.Field && n.Name.ToLower() == name.ToLower(), ct);
        if (exists) throw ApiException.Conflict($"{name} is already a niche in that field.");
        db.Niches.Add(new NicheEntity { Field = input.Field, Name = name, CreatedAt = time.GetUtcNow() });
        db.Record(time, user.ClerkId, "niche.add", $"{input.Field}:{name}");
        await db.SaveChangesAsync(ct);
        return Envelope.Created(new { niches = await AllNichesAsync(db, ct) });
    }

    internal static async Task<OpeningWithCounts> WrapAsync(AppDbContext db, Guid id, CancellationToken ct)
    {
        var opening = Mapping.ToDomain(await db.Openings.AsNoTracking().Include(o => o.QueueEntries).Include(o => o.Decisions).AsSplitQuery().FirstAsync(o => o.Id == id, ct));
        return new OpeningWithCounts(OpeningSummary.From(opening), Queue.Counts(opening));
    }
}
