using FluentValidation;
using JobRotator.Api.Auth;
using JobRotator.Api.Data;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using JobRotator.Api.Http;
using JobRotator.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace JobRotator.Api.Endpoints;

public static class OffersEndpoints
{
    public static void MapOffers(this RouteGroupBuilder v1)
    {
        var offers = v1.MapGroup("/me/offers").RequireAuthorization(Policies.Member).RequireRateLimiting(RateLimiting.UserWrites);
        offers.MapGet("", ListAsync);
        offers.MapPost("/{openingId:guid}", AnswerAsync).Validate<OfferAnswerInput>();
    }

    /// <summary>The offers this member holds right now, soonest deadline first.</summary>
    private static async Task<IResult> ListAsync(CurrentUser user, AppDbContext db, CancellationToken ct)
    {
        var memberId = await user.MemberIdAsync();
        var rows = await db.Openings.AsNoTracking()
            .Where(o => o.Status == OpeningStatus.Open)
            .SelectMany(o => o.QueueEntries.Where(q => q.MemberId == memberId && q.State == QueueState.Offered), (o, q) => new
            {
                OpeningId = o.Id,
                o.Title,
                Employer = db.Employers.Where(e => e.Id == o.EmployerId).Select(e => e.Name).First(),
                o.Location,
                o.Start,
                o.End,
                o.PayAmount,
                o.PayPeriod,
                q.RespondBy,
            })
            .OrderBy(r => r.RespondBy).ThenBy(r => r.Title)
            .ToListAsync(ct);

        return Envelope.Ok(new
        {
            offers = rows.Select(r => new OfferView(
                r.OpeningId, r.Title, r.Employer, r.Location, r.Start, r.End,
                r.PayAmount is { } amount && r.PayPeriod is { } period ? new Pay(amount, period) : null,
                r.RespondBy!.Value)).ToList(),
        });
    }

    private static async Task<IResult> AnswerAsync(
        Guid openingId, OfferAnswerInput input, CurrentUser user, AppDbContext db, RotationEngine engine,
        OfferNotifier notifier, CancellationToken ct)
    {
        var memberId = await user.MemberIdAsync();
        // Someone who is not in this line cannot tell whether the opening exists.
        if (!await db.QueueEntries.AsNoTracking().AnyAsync(q => q.OpeningId == openingId && q.MemberId == memberId, ct))
            throw ApiException.NotFound();

        var accept = input.Accept!.Value;
        // An offer made before staff asked everyone to sign a new agreement stays open, but a yes waits for the signature.
        // Passing is always allowed.
        if (accept)
        {
            var who = await db.Members.AsNoTracking().Where(m => m.Id == memberId)
                .Select(m => new { Signed = m.AgreementVersion != null, Confirmed = m.PhoneVerifiedAt != null }).FirstOrDefaultAsync(ct);
            if (who is null || !TrustRules.FinishedJoining(who.Signed, who.Confirmed))
                throw ApiException.Conflict(TrustRules.PhoneCheck
                    ? "Sign the member agreement and confirm your phone number first. Your offer stays open until its deadline."
                    : "Sign the member agreement first. Your offer stays open until its deadline.");
        }
        try
        {
            await notifier.SendAsync(await engine.RespondToOfferAsync(openingId, memberId, accept, ct), ct);
        }
        catch (EngineException e) when (e.Error == EngineError.OfferEnded)
        {
            // The engine already saved the expiry and moved the line on: tell the next person before saying no.
            await notifier.SendAsync(e.Offers, ct);
            throw ApiException.Conflict("This offer has ended.");
        }
        catch (EngineException e) when (e.Error == EngineError.NotOffered)
        {
            throw ApiException.Conflict("This offer is no longer open. The company may have changed or closed the role.");
        }
        catch (EngineException e) when (e.Error == EngineError.AlreadyAnswered)
        {
            throw ApiException.Conflict("You have already answered this offer.");
        }
        catch (EngineException e) when (e.Error == EngineError.NotFound)
        {
            throw ApiException.NotFound();
        }

        return Envelope.Ok(new { message = accept ? "You accepted the offer. You are placed." : "You passed on the offer." });
    }
}

public record OfferView(Guid OpeningId, string Title, string Employer, Location Location, DateOnly Start, DateOnly? End, Pay? Pay, DateTimeOffset RespondBy);

/// <summary><c>accept</c> must be sent: a missing value must never count as a no.</summary>
public record OfferAnswerInput(bool? Accept);

public sealed class OfferAnswerValidator : AbstractValidator<OfferAnswerInput>
{
    public OfferAnswerValidator() =>
        RuleFor(x => x.Accept).NotNull().WithMessage("Say whether you accept or pass.");
}
