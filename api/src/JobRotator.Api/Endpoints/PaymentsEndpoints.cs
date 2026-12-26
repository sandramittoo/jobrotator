using System.Text;
using FluentValidation;
using JobRotator.Api.Auth;
using JobRotator.Api.Config;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Http;
using JobRotator.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Stripe;

namespace JobRotator.Api.Endpoints;

/// <summary>Which advert to buy, and optionally the opening a featured advert is for.</summary>
public record AdvertCheckoutInput(string? PlanId, Guid? OpeningId);

public sealed class AdvertCheckoutValidator : AbstractValidator<AdvertCheckoutInput>
{
    public AdvertCheckoutValidator() =>
        RuleFor(x => x.PlanId).Must(id => PlanCatalog.FindAdvert(id) is not null).WithMessage("Choose a package.");
}

/// <summary>A payment as staff see it.</summary>
public record PaymentView(
    Guid Id, string Kind, string StripeSessionId, long AmountCents, string Currency, string Status,
    Guid? EmployerId, Guid? MemberId, string PlanId, DateTimeOffset CreatedAt, string? Who);

/// <summary>A member's membership as Stripe has it. <c>live</c> is false once it has ended; a member without one has never paid.</summary>
public record SubscriptionView(
    MembershipId Plan, string Status, bool Live, long MonthlyCents, DateTimeOffset? CurrentPeriodEnd, bool CancelAtPeriodEnd);

/// <summary><c>renew</c> false stops the membership at the end of the paid month; true keeps it going.</summary>
public record RenewalInput(bool? Renew);

public sealed class RenewalValidator : AbstractValidator<RenewalInput>
{
    public RenewalValidator() => RuleFor(x => x.Renew).NotNull().WithMessage("Say whether to keep the membership.");
}

/// <summary>Stripe Checkout for adverts, member subscriptions and buyouts, the webhook that records what was paid, and staff's list of payments.</summary>
public static class PaymentsEndpoints
{
    private const int ListLimit = 200;
    private const int SignatureToleranceSeconds = 300;
    private const string CheckoutFailed = "We could not start the checkout. Please try again.";
    private const string ChangeFailed = "We could not change your membership just now. Nothing was changed. Please try again.";

    public static void MapPayments(this RouteGroupBuilder v1)
    {
        // Anyone may buy an advert, as on the site today. An advert for a particular opening needs that opening's employer.
        v1.MapPost("/checkout/advert", AdvertAsync).AllowAnonymous().Validate<AdvertCheckoutInput>();
        v1.MapGet("/checkout/config", Config).AllowAnonymous();
        v1.MapGet("/checkout/sessions/{id}", StatusAsync).AllowAnonymous();
        v1.MapGet("/me/subscription", MySubscriptionAsync).RequireAuthorization(Policies.Member);
        v1.MapPatch("/me/subscription", RenewalAsync).RequireAuthorization(Policies.Member).RequireRateLimiting(RateLimiting.UserWrites).Validate<RenewalInput>();
        v1.MapPost("/me/subscription/card", CardAsync).RequireAuthorization(Policies.Member).RequireRateLimiting(RateLimiting.UserWrites);
        v1.MapPost("/me/subscription/checkout", SubscriptionAsync).RequireAuthorization(Policies.Member);
        v1.MapPost("/me/buyouts/{id:guid}/checkout", BuyoutAsync).RequireAuthorization(Policies.Employer);
        // Anonymous, but nothing is read until the signature over the raw body checks out.
        v1.MapPost("/webhooks/stripe", WebhookAsync).AllowAnonymous().DisableAntiforgery();
        v1.MapGet("/admin/payments", ListAsync).RequireAuthorization(Policies.Admin);
    }

    /// <summary>Whether the site can take payments here, and whether they are only a test, so it can say so before anyone presses pay.</summary>
    private static IResult Config(IStripeGateway stripe) => Envelope.Ok(new { enabled = stripe.Enabled, testMode = stripe.TestMode });

    private static async Task<IResult> AdvertAsync(
        AdvertCheckoutInput input, HttpContext http, CurrentUser user, AppDbContext db, IStripeGateway stripe, IOptions<AppOptions> options,
        ILogger<IStripeGateway> log, CancellationToken ct)
    {
        var plan = PlanCatalog.FindAdvert(input.PlanId)!;
        var metadata = new Dictionary<string, string> { ["kind"] = "advert", ["planId"] = plan.Id };

        if (input.OpeningId is { } openingId)
        {
            var employerId = await user.EmployerIdAsync();
            if (!await db.Openings.AsNoTracking().AnyAsync(o => o.Id == openingId && o.EmployerId == employerId, ct))
                throw ApiException.NotFound();
            metadata["openingId"] = openingId.ToString();
            metadata["employerId"] = employerId.ToString();
        }
        else if (http.User.Identity?.IsAuthenticated == true && await user.RoleAsync() == Role.Employer)
            metadata["employerId"] = (await user.EmployerIdAsync()).ToString();

        // A company comes back to the opening it paid for; anyone else to the home page.
        var (done, cancelled) = ReturnTo(options.Value, input.OpeningId is null ? "/" : "/hire");
        var url = await OpenAsync(stripe, log, new CheckoutRequest(
            $"Job Rotator: {plan.Name}", plan.Blurb, plan.Cents, PlanCatalog.AdvertTaxCode, Monthly: false, metadata, CustomerEmail: null,
            done, cancelled, PlanCatalog.PaymentMethodTypes), ct);
        return Envelope.Ok(new { url });
    }

    /// <summary>A company pays the buyout a member accepted. The amount is the one that was promised, never one the browser sends.</summary>
    private static async Task<IResult> BuyoutAsync(
        Guid id, CurrentUser user, AppDbContext db, IStripeGateway stripe, IOptions<AppOptions> options, ILogger<IStripeGateway> log, CancellationToken ct)
    {
        var employerId = await user.EmployerIdAsync();
        var row = await db.Buyouts.AsNoTracking().Where(b => b.Id == id && b.EmployerId == employerId)
            .Join(db.Members, b => b.MemberId, m => m.Id, (b, m) => new { b.Status, b.FundedAt, b.AmountCents, b.Role, b.MemberId, m.Name })
            .Join(db.Employers.Where(e => e.Id == employerId), _ => true, _ => true, (b, e) => new { b, e.Email }).SingleOrDefaultAsync(ct)
            ?? throw ApiException.NotFound();
        if (row.b.FundedAt is not null) throw ApiException.Conflict("You have already paid this buyout.");
        if (row.b.Status == BuyoutStatus.Paid) throw ApiException.Conflict("This buyout is already settled.");
        if (row.b.Status != BuyoutStatus.Accepted) throw ApiException.Conflict("You can pay once they have accepted.");

        var metadata = new Dictionary<string, string>
        {
            ["kind"] = "buyout",
            ["buyoutId"] = id.ToString(),
            ["employerId"] = employerId.ToString(),
            ["memberId"] = row.b.MemberId.ToString(),
        };
        var (done, cancelled) = ReturnTo(options.Value, "/hire", "tab=payments&");
        var url = await OpenAsync(stripe, log, new CheckoutRequest(
            $"Job Rotator: contract buyout for {EmployersEndpoints.FirstName(row.b.Name)}", $"Startup money, paid on to them in full. Role: {row.b.Role}",
            row.b.AmountCents, TaxCode: null, Monthly: false, metadata, row.Email, done, cancelled, PlanCatalog.PaymentMethodTypes), ct);
        return Envelope.Ok(new { url });
    }

    private static async Task<IResult> MySubscriptionAsync(CurrentUser user, AppDbContext db, CancellationToken ct)
    {
        var memberId = await user.MemberIdAsync();
        var row = await db.Subscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.MemberId == memberId, ct);
        var receipts = await ReceiptsEndpoints.ViewsAsync(db, db.Payments.AsNoTracking().Where(p => p.MemberId == memberId && p.Kind == "membership" && p.Status == "paid"), ct);
        return Envelope.Ok(new { subscription = row is null ? null : View(row), receipts });
    }

    /// <summary>Where a member changes the card their membership is charged to: a page at Stripe, so card details never touch this site.</summary>
    private static async Task<IResult> CardAsync(
        CurrentUser user, AppDbContext db, IStripeGateway stripe, IOptions<AppOptions> options, ILogger<IStripeGateway> log, CancellationToken ct)
    {
        var memberId = await user.MemberIdAsync();
        var row = await db.Subscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.MemberId == memberId, ct);
        if (row is not { StripeCustomerId: { } customer, StripeSubscriptionId: { } subscription } || !StripeWebhookProcessor.Live(row.Status)) throw ApiException.Conflict("You have no paid membership, so there is no card to change.");
        try
        {
            return Envelope.Ok(new { url = await stripe.CardPageAsync(customer, subscription, $"{SiteUrl(options.Value)}/account?tab=membership", ct) });
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or ApiException))
        {
            log.LogError(ex, "Could not open Stripe's card page");
            throw ApiException.Upstream("We could not open the card page. Please try again in a moment.");
        }
    }

    private static SubscriptionView View(SubscriptionEntity s) => new(
        s.Plan, s.Status, StripeWebhookProcessor.Live(s.Status), PlanCatalog.MembershipCents(s.Plan), s.CurrentPeriodEnd, s.CancelAtPeriodEnd);

    /// <summary>Stops the membership renewing, or changes their mind before it ends. The month already paid for always runs its course.</summary>
    private static async Task<IResult> RenewalAsync(
        RenewalInput input, CurrentUser user, AppDbContext db, IStripeGateway stripe, StripeWebhookProcessor processor, ILogger<IStripeGateway> log, CancellationToken ct)
    {
        var memberId = await user.MemberIdAsync();
        var row = await db.Subscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.MemberId == memberId, ct);
        if (row?.StripeSubscriptionId is not { } id || !StripeWebhookProcessor.Live(row.Status)) throw ApiException.Conflict("You have no paid membership to change.");
        if (row.CancelAtPeriodEnd == input.Renew!.Value)
            await AtStripeAsync(() => stripe.SetCancelAtPeriodEndAsync(id, cancel: !input.Renew.Value, ct), processor, log, ct);
        return await MySubscriptionAsync(user, db, ct);
    }

    /// <summary>
    /// The member picked another plan on their profile. One who pays monthly moves to the new price, and one who moves to the free
    /// plan stops being charged. Called before the plan is saved: if Stripe cannot do it, nothing changes on either side.
    /// </summary>
    internal static async Task PlanChangingAsync(
        Guid memberId, MembershipId plan, AppDbContext db, IStripeGateway stripe, StripeWebhookProcessor processor, ILogger log, CancellationToken ct)
    {
        var row = await db.Subscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.MemberId == memberId, ct);
        if (row?.StripeSubscriptionId is not { } id || !StripeWebhookProcessor.Live(row.Status)) return;
        await AtStripeAsync(() => PlanCatalog.MembershipCents(plan) == 0
            ? stripe.SetCancelAtPeriodEndAsync(id, cancel: true, ct)
            : stripe.ChangePlanAsync(id, plan, ct), processor, log, ct);
    }

    private static async Task AtStripeAsync(Func<Task<Subscription>> change, StripeWebhookProcessor processor, ILogger log, CancellationToken ct)
    {
        Subscription changed;
        try
        {
            changed = await change();
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or ApiException))
        {
            log.LogError(ex, "Stripe could not change a subscription");
            throw ApiException.Upstream(ChangeFailed);
        }
        await processor.ApplyAsync(changed, ct);
    }

    private static async Task<IResult> SubscriptionAsync(
        CurrentUser user, AppDbContext db, IStripeGateway stripe, IOptions<AppOptions> options, ILogger<IStripeGateway> log, CancellationToken ct)
    {
        var memberId = await user.MemberIdAsync();
        var member = await db.Members.AsNoTracking().Where(m => m.Id == memberId).Select(m => new { m.Plan, m.Email }).FirstAsync(ct);
        if (member.Plan == MembershipId.Volunteer) throw ApiException.Validation(new Dictionary<string, string>(), "The volunteer plan is free.");

        if (await db.Subscriptions.AsNoTracking().Where(s => s.MemberId == memberId).Select(s => s.Status).FirstOrDefaultAsync(ct) is { } status
            && StripeWebhookProcessor.Live(status))
            throw ApiException.Conflict("Your membership is already set up, so you were not charged again.");

        var metadata = new Dictionary<string, string>
        {
            ["kind"] = "membership",
            ["memberId"] = memberId.ToString(),
            ["plan"] = member.Plan.ToString().ToLowerInvariant(),
        };
        var (done, cancelled) = ReturnTo(options.Value, "/account");
        var url = await OpenAsync(stripe, log, new CheckoutRequest(
            $"Job Rotator: {PlanCatalog.MembershipName(member.Plan)} membership", PlanCatalog.MembershipWho(member.Plan),
            PlanCatalog.MembershipCents(member.Plan), TaxCode: null, Monthly: true, metadata, member.Email,
            done, cancelled, PlanCatalog.PaymentMethodTypes), ct);
        return Envelope.Ok(new { url });
    }

    /// <summary>
    /// Confirms a finished Checkout session for the page Stripe sent the buyer back to. Anyone holding the session id may ask,
    /// as with the old site route: the answer is only paid or not, what kind of thing was bought and the amount, never who paid.
    /// What Stripe says here is recorded at once, so a late or missing webhook never leaves someone paid but with nothing to show.
    /// </summary>
    private static async Task<IResult> StatusAsync(string id, IStripeGateway stripe, StripeWebhookProcessor processor, CancellationToken ct)
    {
        if (!id.StartsWith("cs_", StringComparison.Ordinal) || id.Length > 255) throw ApiException.BadRequest("Missing session.");
        var status = await stripe.GetCheckoutAsync(id, ct) ?? throw new ApiException(404, "We could not find that payment.");
        if (status is { Paid: true, Session: { } session }) await processor.ConfirmAsync(session, ct);
        return Envelope.Ok(new
        {
            paid = status.Paid,
            amountCents = status.AmountCents,
            currency = status.Currency,
            kind = status.Session?.Metadata?.GetValueOrDefault("kind"),
            forOpening = status.Session?.Metadata?.ContainsKey("openingId") ?? false,
            testMode = stripe.TestMode,
        });
    }

    /// <summary>Where Stripe sends the buyer afterwards: when it is paid, and when they change their mind.</summary>
    private static (string Done, string Cancelled) ReturnTo(AppOptions o, string path, string tab = "") =>
        ($"{SiteUrl(o)}{path}?{tab}checkout=success&session_id={{CHECKOUT_SESSION_ID}}", $"{SiteUrl(o)}{path}?{tab}checkout=cancelled");

    private static string SiteUrl(AppOptions o) => (o.SiteUrl ?? throw new InvalidOperationException("SITE_URL is not set.")).TrimEnd('/');

    /// <summary>Opens the session. Whatever goes wrong at Stripe is logged here and told to the buyer in plain words.</summary>
    private static async Task<string> OpenAsync(IStripeGateway stripe, ILogger log, CheckoutRequest request, CancellationToken ct)
    {
        try
        {
            return await stripe.CreateCheckoutAsync(request, ct);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or ApiException))
        {
            log.LogError(ex, "Stripe could not open a checkout session");
            throw ApiException.Upstream(CheckoutFailed);
        }
    }

    private static async Task<IResult> WebhookAsync(
        HttpRequest request, StripeWebhookProcessor processor, IOptions<AppOptions> options, CancellationToken ct)
    {
        var secret = options.Value.StripeWebhookSecret;
        if (string.IsNullOrWhiteSpace(secret)) throw new ApiException(503, DisabledStripeGateway.Message);

        // The signature covers the exact bytes Stripe sent, so the body is read as text and never bound to a model.
        using var reader = new StreamReader(request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(ct);

        Event stripeEvent;
        try
        {
            // Not pinned to this SDK's API version: the endpoint keeps whichever version it was created with, and the
            // handlers only read fields that every recent version has.
            stripeEvent = EventUtility.ConstructEvent(body, request.Headers["Stripe-Signature"].ToString(), secret, SignatureToleranceSeconds, throwOnApiVersionMismatch: false);
        }
        // Stripe.net parses with Newtonsoft, so a signed body that is not JSON surfaces as a JsonReaderException, not a StripeException.
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw ApiException.BadRequest("That webhook could not be verified.");
        }

        await processor.ProcessAsync(stripeEvent, ct);
        return Envelope.Ok();
    }

    private static async Task<IResult> ListAsync(AppDbContext db, CancellationToken ct)
    {
        var rows = await db.Payments.AsNoTracking().OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id).Take(ListLimit)
            .Select(p => new
            {
                p,
                Employer = db.Employers.Where(e => e.Id == p.EmployerId).Select(e => e.Name).FirstOrDefault(),
                Member = db.Members.Where(m => m.Id == p.MemberId).Select(m => m.Name).FirstOrDefault(),
            }).ToListAsync(ct);
        var plans = await db.Subscriptions.AsNoTracking().Where(s => s.Status == "active" || s.Status == "trialing").Select(s => s.Plan).ToListAsync(ct);
        return Envelope.Ok(new
        {
            // The company for a buyout, whoever else it concerns: it is the one that paid.
            payments = rows.Select(r => new PaymentView(
                r.p.Id, r.p.Kind, r.p.StripeSessionId, r.p.AmountCents, r.p.Currency, r.p.Status, r.p.EmployerId, r.p.MemberId, r.p.PlanId, r.p.CreatedAt,
                r.Employer ?? r.Member)).ToList(),
            // Over every payment, not only the ones listed.
            totalCents = await db.Payments.Where(p => p.Status == "paid").SumAsync(p => p.AmountCents, ct),
            payingMembers = plans.Count,
            monthlyCents = plans.Sum(PlanCatalog.MembershipCents),
        });
    }
}
