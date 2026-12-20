using System.Text;
using FluentValidation;
using JobRotator.Api.Auth;
using JobRotator.Api.Config;
using JobRotator.Api.Data;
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
    Guid? EmployerId, Guid? MemberId, string PlanId, DateTimeOffset CreatedAt);

/// <summary>Stripe Checkout for adverts and member subscriptions, the webhook that records what was paid, and staff's list of payments.</summary>
public static class PaymentsEndpoints
{
    private const int ListLimit = 200;
    private const int SignatureToleranceSeconds = 300;
    private const string CheckoutFailed = "We could not start the checkout. Please try again.";

    public static void MapPayments(this RouteGroupBuilder v1)
    {
        // Anyone may buy an advert, as on the site today. An advert for a particular opening needs that opening's employer.
        v1.MapPost("/checkout/advert", AdvertAsync).AllowAnonymous().Validate<AdvertCheckoutInput>();
        v1.MapGet("/checkout/sessions/{id}", StatusAsync).AllowAnonymous();
        v1.MapPost("/me/subscription/checkout", SubscriptionAsync).RequireAuthorization(Policies.Member);
        // Anonymous, but nothing is read until the signature over the raw body checks out.
        v1.MapPost("/webhooks/stripe", WebhookAsync).AllowAnonymous().DisableAntiforgery();
        v1.MapGet("/admin/payments", ListAsync).RequireAuthorization(Policies.Admin);
    }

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

        var site = SiteUrl(options.Value);
        var url = await OpenAsync(stripe, log, new CheckoutRequest(
            $"Job Rotator: {plan.Name}", plan.Blurb, plan.Cents, PlanCatalog.AdvertTaxCode, Monthly: false, metadata, CustomerEmail: null,
            $"{site}/?checkout=success&session_id={{CHECKOUT_SESSION_ID}}", $"{site}/?checkout=cancelled", PlanCatalog.PaymentMethodTypes), ct);
        return Envelope.Ok(new { url });
    }

    private static async Task<IResult> SubscriptionAsync(
        CurrentUser user, AppDbContext db, IStripeGateway stripe, IOptions<AppOptions> options, ILogger<IStripeGateway> log, CancellationToken ct)
    {
        var memberId = await user.MemberIdAsync();
        var member = await db.Members.AsNoTracking().Where(m => m.Id == memberId).Select(m => new { m.Plan, m.Email }).FirstAsync(ct);
        if (member.Plan == MembershipId.Volunteer) throw ApiException.Validation(new Dictionary<string, string>(), "The volunteer plan is free.");

        var metadata = new Dictionary<string, string>
        {
            ["kind"] = "membership",
            ["memberId"] = memberId.ToString(),
            ["plan"] = member.Plan.ToString().ToLowerInvariant(),
        };
        var site = SiteUrl(options.Value);
        var url = await OpenAsync(stripe, log, new CheckoutRequest(
            $"Job Rotator: {PlanCatalog.MembershipName(member.Plan)} membership", PlanCatalog.MembershipWho(member.Plan),
            PlanCatalog.MembershipCents(member.Plan), TaxCode: null, Monthly: true, metadata, member.Email,
            $"{site}/?checkout=success&session_id={{CHECKOUT_SESSION_ID}}", $"{site}/?checkout=cancelled", PlanCatalog.PaymentMethodTypes), ct);
        return Envelope.Ok(new { url });
    }

    /// <summary>
    /// Confirms a finished Checkout session for the page Stripe sent the buyer back to. Anyone holding the session id may ask,
    /// as with the old site route: the answer is only paid or not and the amount, never who paid.
    /// </summary>
    private static async Task<IResult> StatusAsync(string id, IStripeGateway stripe, CancellationToken ct)
    {
        if (!id.StartsWith("cs_", StringComparison.Ordinal) || id.Length > 255) throw ApiException.BadRequest("Missing session.");
        var status = await stripe.GetCheckoutAsync(id, ct) ?? throw new ApiException(404, "We could not find that payment.");
        return Envelope.Ok(new { paid = status.Paid, amountCents = status.AmountCents, currency = status.Currency });
    }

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
        var rows = await db.Payments.AsNoTracking().OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id).Take(ListLimit).ToListAsync(ct);
        return Envelope.Ok(new
        {
            payments = rows.Select(p => new PaymentView(p.Id, p.Kind, p.StripeSessionId, p.AmountCents, p.Currency, p.Status, p.EmployerId, p.MemberId, p.PlanId, p.CreatedAt)).ToList(),
        });
    }
}
