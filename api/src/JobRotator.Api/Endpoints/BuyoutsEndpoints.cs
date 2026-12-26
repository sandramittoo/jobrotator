using FluentValidation;
using JobRotator.Api.Auth;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using JobRotator.Api.Http;
using JobRotator.Api.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace JobRotator.Api.Endpoints;

public static class BuyoutsEndpoints
{
    public const long MaxAmountCents = 10_000_000;
    private const string LivePairIndex = "ux_buyouts_live_pair";
    private const string AlreadyOffered = "You have already sent this person a buyout offer.";

    public static void MapBuyouts(this RouteGroupBuilder v1)
    {
        // One path, two readers: the list a caller gets depends on their role, so the group only asks for a sign-in.
        var buyouts = v1.MapGroup("/me/buyouts").RequireAuthorization().RequireRateLimiting(RateLimiting.UserWrites);
        buyouts.MapGet("", ListAsync);
        buyouts.MapPost("", OfferAsync).RequireAuthorization(Policies.Employer).Validate<NewBuyoutInput>();
        buyouts.MapPost("/{id:guid}", AnswerAsync).RequireAuthorization(Policies.Member).Validate<BuyoutAnswerInput>();

        buyouts.MapDelete("/{id:guid}", WithdrawAsync).RequireAuthorization(Policies.Employer);

        v1.MapPost("/admin/buyouts/{id:guid}/paid", MarkPaidAsync).RequireAuthorization(Policies.Admin);
        v1.MapDelete("/admin/buyouts/{id:guid}", CancelAsync).RequireAuthorization(Policies.Admin);
    }

    /// <summary>An employer sees the buyouts they sent; a member sees the ones sent to them. Newest first.</summary>
    private static async Task<IResult> ListAsync(CurrentUser user, AppDbContext db, CancellationToken ct)
    {
        IQueryable<BuyoutEntity> mine = (await user.RoleAsync()) switch
        {
            Role.Employer => ByEmployer(db, await user.EmployerIdAsync()),
            Role.Member => ByMember(db, await user.MemberIdAsync()),
            _ => throw ApiException.Forbidden(),
        };
        return Envelope.Ok(new { buyouts = await ViewsAsync(db, mine, ct) });
    }

    private static IQueryable<BuyoutEntity> ByEmployer(AppDbContext db, Guid employerId) => db.Buyouts.Where(b => b.EmployerId == employerId);

    private static IQueryable<BuyoutEntity> ByMember(AppDbContext db, Guid memberId) => db.Buyouts.Where(b => b.MemberId == memberId);

    /// <summary>
    /// An employer may only offer to someone who was placed with them, which is to say through one of their openings
    /// (a placement carries its opening, not its employer). Anything else is a 404, so the answer never says whether
    /// that person exists.
    /// </summary>
    private static async Task<IResult> OfferAsync(NewBuyoutInput input, CurrentUser user, AppDbContext db, TimeProvider time, OfferNotifier notifier, CancellationToken ct)
    {
        var employerId = await user.EmployerIdAsync();
        var memberId = input.MemberId!.Value;

        var placed = await db.Placements.AsNoTracking().AnyAsync(p =>
            p.MemberId == memberId && p.OpeningId != null
            && (input.OpeningId == null || p.OpeningId == input.OpeningId)
            && db.Openings.Any(o => o.Id == p.OpeningId && o.EmployerId == employerId), ct);
        if (!placed) throw ApiException.NotFound();

        var status = await db.Members.AsNoTracking().Where(m => m.Id == memberId).Select(m => m.Status).FirstAsync(ct);
        if (status == MemberStatus.Hired) throw ApiException.Conflict("That person has already been hired.");
        if (await db.Buyouts.AnyAsync(b => b.MemberId == memberId && b.EmployerId == employerId && b.Status != BuyoutStatus.Declined, ct))
            throw ApiException.Conflict(AlreadyOffered);

        var row = new BuyoutEntity
        {
            Id = Guid.NewGuid(),
            MemberId = memberId,
            EmployerId = employerId,
            OpeningId = input.OpeningId,
            Role = input.Role.Trim(),
            AmountCents = input.Amount!.Value,
            Message = input.Message?.Trim() ?? "",
            Status = BuyoutStatus.Offered,
            CreatedAt = time.GetUtcNow(),
        };
        db.Buyouts.Add(row);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: LivePairIndex })
        {
            // A second request for the same pair got in between the check above and this save.
            throw ApiException.Conflict(AlreadyOffered);
        }
        // Saved: tell the member. A mail that fails is logged inside and never fails the offer.
        await notifier.SendBuyoutAsync(row.Id, ct);
        return Envelope.Created(new { buyout = (await ViewsAsync(db, db.Buyouts.Where(b => b.Id == row.Id), ct)).Single() });
    }

    private static async Task<IResult> AnswerAsync(
        Guid id, BuyoutAnswerInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier, CancellationToken ct)
    {
        var memberId = await user.MemberIdAsync();
        // Someone else's buyout looks exactly like one that does not exist.
        if (!await db.Buyouts.AsNoTracking().AnyAsync(b => b.Id == id && b.MemberId == memberId, ct)) throw ApiException.NotFound();

        var accept = input.Accept!.Value;
        // A yes turns down every other offer they have, so those companies are told as well.
        var others = accept
            ? await db.Buyouts.AsNoTracking().Where(b => b.MemberId == memberId && b.Id != id && b.Status == BuyoutStatus.Offered).Select(b => b.Id).ToListAsync(ct)
            : [];
        try
        {
            await notifier.SendAsync(await engine.RespondToBuyoutAsync(id, memberId, accept, ct), ct);
        }
        catch (EngineException e) when (e.Error == EngineError.AlreadyAnswered)
        {
            throw ApiException.Conflict("You have already answered this buyout.");
        }
        catch (EngineException e) when (e.Error == EngineError.AlreadyHired)
        {
            throw ApiException.Conflict("You have already been hired, so you cannot accept another buyout.");
        }
        catch (EngineException e) when (e.Error == EngineError.NotFound)
        {
            throw ApiException.NotFound();
        }

        foreach (var answered in others.Prepend(id)) await notifier.SendBuyoutAnsweredAsync(answered, ct);
        return Envelope.Ok(new { message = accept ? "You accepted the buyout. You are hired." : "You turned down the buyout." });
    }

    /// <summary>A company takes back an offer nobody has answered. Nothing was agreed, so the row goes and the audit log keeps the fact.</summary>
    private static async Task<IResult> WithdrawAsync(Guid id, CurrentUser user, AppDbContext db, OfferNotifier notifier, TimeProvider time, CancellationToken ct)
    {
        var employerId = await user.EmployerIdAsync();
        var row = await ByEmployer(db, employerId).AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct) ?? throw ApiException.NotFound();
        const string answered = "They have already answered this offer, so it cannot be withdrawn.";
        if (row.Status != BuyoutStatus.Offered) throw ApiException.Conflict(answered);
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            // Only while it is still unanswered: an answer arriving at the same moment wins.
            if (await db.Buyouts.Where(b => b.Id == id && b.Status == BuyoutStatus.Offered).ExecuteDeleteAsync(ct) == 0) throw ApiException.Conflict(answered);
            db.Record(time, user.ClerkId, "buyout.withdraw", $"{id}:{row.MemberId}:{row.AmountCents}");
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        await notifier.SendBuyoutOffAsync(row, accepted: false, ct);
        return Envelope.Ok(new { withdrawn = id });
    }

    /// <summary>Admin: the company never paid what the member accepted, so the hire is off and they go back to their lines.</summary>
    private static async Task<IResult> CancelAsync(
        Guid id, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier, TimeProvider time, ILogger<RotationEngine> log, CancellationToken ct)
    {
        var row = await db.Buyouts.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct) ?? throw ApiException.NotFound();
        IReadOnlyList<OfferEvent> offers;
        try
        {
            offers = await engine.CancelBuyoutAsync(id, ct);
        }
        catch (EngineException e) when (e.Error == EngineError.NotFound)
        {
            throw ApiException.NotFound();
        }
        catch (EngineException e) when (e.Error == EngineError.AlreadyAnswered)
        {
            throw ApiException.Conflict("Only a buyout that was accepted and never paid can be called off.");
        }
        await AdminEndpoints.RecordAfterCommitAsync(db, time, log, user.ClerkId, "buyout.cancel", $"{id}:{row.MemberId}:{row.AmountCents}", ct);
        await notifier.SendBuyoutOffAsync(row, accepted: true, ct);
        await notifier.SendAsync(offers, ct);
        return Envelope.Ok(new { cancelled = id });
    }

    /// <summary>Admin: the money has gone to the member. One statement, so only an accepted buyout can move to paid, and only once.</summary>
    private static async Task<IResult> MarkPaidAsync(Guid id, AppDbContext db, TimeProvider time, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var changed = await db.Buyouts.Where(b => b.Id == id && b.Status == BuyoutStatus.Accepted)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, BuyoutStatus.Paid).SetProperty(b => b.PaidAt, now), ct);
        if (changed == 0)
        {
            if (!await db.Buyouts.AnyAsync(b => b.Id == id, ct)) throw ApiException.NotFound();
            throw ApiException.Conflict("Only an accepted buyout can be marked as paid.");
        }
        return Envelope.Ok(new { buyout = (await ViewsAsync(db, db.Buyouts.Where(b => b.Id == id), ct)).Single() });
    }

    /// <summary>
    /// Buyouts with both parties' display names. Only the member's first name is ever shown: employers never see a
    /// surname, and neither side gets an email or phone.
    /// </summary>
    internal static async Task<List<BuyoutView>> ViewsAsync(AppDbContext db, IQueryable<BuyoutEntity> buyouts, CancellationToken ct)
    {
        var rows = await buyouts.AsNoTracking()
            .Join(db.Members, b => b.MemberId, m => m.Id, (b, m) => new { b, MemberName = m.Name })
            .Join(db.Employers, x => x.b.EmployerId, e => e.Id, (x, e) => new { x.b, x.MemberName, EmployerName = e.Name })
            .OrderByDescending(x => x.b.CreatedAt).ThenBy(x => x.b.Id)
            .ToListAsync(ct);
        return [.. rows.Select(x => new BuyoutView(
            x.b.Id, x.b.MemberId, x.b.EmployerId, x.b.OpeningId, x.b.Role, x.b.AmountCents, x.b.Message, x.b.Status,
            x.b.CreatedAt, x.b.RespondedAt, x.b.FundedAt, x.b.PaidAt, x.b.TransferId is not null, EmployersEndpoints.FirstName(x.MemberName), x.EmployerName))];
    }
}

/// <summary>A buyout as the member, the employer or an admin reads it: money in cents, plus who it is between.</summary>
/// <param name="PaidToAccount">The member sent it to their own bank account through Stripe, rather than staff paying them by hand.</param>
public record BuyoutView(
    Guid Id,
    Guid MemberId,
    Guid EmployerId,
    Guid? OpeningId,
    string Role,
    long Amount,
    string Message,
    BuyoutStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RespondedAt,
    DateTimeOffset? FundedAt,
    DateTimeOffset? PaidAt,
    bool PaidToAccount,
    string MemberName,
    string EmployerName);

/// <summary>An employer's buyout offer. <c>amount</c> is in cents, 1 to 10,000,000.</summary>
public record NewBuyoutInput(Guid? MemberId, Guid? OpeningId, string Role, long? Amount, string? Message);

/// <summary><c>accept</c> must be sent: a missing value must never count as a no.</summary>
public record BuyoutAnswerInput(bool? Accept);

public sealed class NewBuyoutValidator : AbstractValidator<NewBuyoutInput>
{
    public NewBuyoutValidator()
    {
        RuleFor(x => x.MemberId).NotNull().WithMessage("Choose who to hire.");
        RuleFor(x => x.Role).Must(v => v is not null && v.Trim().Length is >= 1 and <= 120)
            .WithMessage("Say which role they are being hired for, up to 120 characters.");
        // The amount rules follow buyoutSchema in src/lib/platform/schemas.ts (the demo counts dollars; the API counts cents).
        RuleFor(x => x.Amount).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Enter an amount.")
            .Must(a => a >= 0).WithMessage("The amount cannot be negative.")
            .Must(a => a >= 1).WithMessage("Enter an amount above zero.")
            .Must(a => a <= BuyoutsEndpoints.MaxAmountCents).WithMessage("Keep the buyout at 100,000 dollars or less.");
        RuleFor(x => x.Message).Must(v => v is null || v.Trim().Length <= 500).WithMessage("Keep the note to 500 characters or fewer.");
    }
}

public sealed class BuyoutAnswerValidator : AbstractValidator<BuyoutAnswerInput>
{
    public BuyoutAnswerValidator() =>
        RuleFor(x => x.Accept).NotNull().WithMessage("Say whether you accept or turn it down.");
}
