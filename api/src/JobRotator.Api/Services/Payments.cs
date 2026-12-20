using JobRotator.Api.Config;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using Stripe;
using Stripe.Checkout;

namespace JobRotator.Api.Services;

/// <summary>One Checkout session to open: what is being sold and where the buyer lands afterwards.</summary>
public sealed record CheckoutRequest(
    string Name, string Description, long AmountCents, string? TaxCode, bool Monthly,
    IReadOnlyDictionary<string, string> Metadata, string? CustomerEmail, string SuccessUrl, string CancelUrl,
    IReadOnlyList<string> PaymentMethodTypes);

/// <summary>What a finished Checkout session says about the money: whether it was paid, and how much.</summary>
public sealed record CheckoutStatus(bool Paid, long AmountCents, string Currency);

/// <summary>The one thing the API asks Stripe to create. Tests swap it for a fake so nothing calls Stripe.</summary>
public interface IStripeGateway
{
    /// <summary>Opens a Checkout session and returns its hosted page URL.</summary>
    Task<string> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct);

    /// <summary>Cancels a subscription at once. One that is already cancelled, or that Stripe does not know, counts as done.</summary>
    Task CancelSubscriptionAsync(string subscriptionId, CancellationToken ct);

    /// <summary>Looks up a Checkout session by id, so the site can confirm a payment without trusting its own URL. Null when Stripe does not know the id.</summary>
    Task<CheckoutStatus?> GetCheckoutAsync(string sessionId, CancellationToken ct);
}

/// <summary>The packages employers can buy and the prices members pay, ported from <c>src/lib/plans.ts</c> and <c>src/lib/platform/membership.ts</c>.</summary>
public static class PlanCatalog
{
    public const string Currency = "CAD";
    /// <summary>Stripe's tax code for an electronically supplied service, which is what an online job advert is.</summary>
    public const string AdvertTaxCode = "txcd_10000000";
    public const string Featured = "featured";
    public const int FeaturedDays = 30;
    /// <summary>Card only, so a completed session is always paid and never waits on a slow payment method.</summary>
    public static readonly IReadOnlyList<string> PaymentMethodTypes = ["card"];

    public sealed record Advert(string Id, string Name, string Blurb, long Cents);

    public static readonly IReadOnlyList<Advert> Adverts =
    [
        new("standard", "Standard listing", "Your role on the job board for 30 days.", 9900),
        new(Featured, "Featured listing", "Top placement and a spot on the home page.", 24900),
    ];

    public static Advert? FindAdvert(string? id) => Adverts.FirstOrDefault(a => a.Id == id);

    /// <summary>A member's monthly price in cents; the volunteer plan is free.</summary>
    public static long MembershipCents(MembershipId plan) => plan switch
    {
        MembershipId.Student => 500,
        MembershipId.Standard => 1000,
        MembershipId.Senior => 500,
        _ => 0,
    };

    public static string MembershipName(MembershipId plan) => plan switch
    {
        MembershipId.Student => "Student",
        MembershipId.Senior => "Senior",
        MembershipId.Volunteer => "Volunteer",
        _ => "Standard",
    };

    public static string MembershipWho(MembershipId plan) => plan switch
    {
        MembershipId.Student => "Students and graduates in their first two years",
        MembershipId.Senior => "Members aged 60 and over",
        MembershipId.Volunteer => "Volunteer and community roles only",
        _ => "Anyone looking for work or extra shifts",
    };
}

/// <summary>
/// The gateway when no Stripe keys are set: nothing can be bought, so opening a session answers 503 in the usual envelope.
/// With payments off no Stripe subscription can exist, so cancelling one succeeds and never blocks a deleted account.
/// </summary>
public sealed class DisabledStripeGateway : IStripeGateway
{
    public const string Message = "Payments are not set up yet.";

    public Task<string> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct) => throw new ApiException(503, Message);

    public Task CancelSubscriptionAsync(string subscriptionId, CancellationToken ct) => Task.CompletedTask;

    public Task<CheckoutStatus?> GetCheckoutAsync(string sessionId, CancellationToken ct) => throw new ApiException(503, Message);
}

/// <summary>Talks to Stripe with STRIPE_SECRET_KEY. The client is built on first use, so the key is only needed when a session is opened.</summary>
public sealed class StripeGateway(IOptions<AppOptions> options) : IStripeGateway
{
    private SessionService? _sessions;
    private SubscriptionService? _subscriptions;

    /// <summary>Stripe answers 404 / resource_missing for an unknown subscription, and 400 "A canceled subscription can only update..." for one already cancelled.</summary>
    private static bool AlreadyEnded(StripeException ex) =>
        ex.HttpStatusCode == System.Net.HttpStatusCode.NotFound
        || ex.StripeError?.Code == "resource_missing"
        || (ex.StripeError?.Message ?? ex.Message).Contains("canceled subscription", StringComparison.OrdinalIgnoreCase)
        || (ex.StripeError?.Message ?? ex.Message).Contains("already canceled", StringComparison.OrdinalIgnoreCase);

    public async Task CancelSubscriptionAsync(string subscriptionId, CancellationToken ct)
    {
        var key = options.Value.StripeSecretKey;
        if (string.IsNullOrWhiteSpace(key)) throw new ApiException(503, "Stripe is not configured on this deployment.");
        _subscriptions ??= new SubscriptionService(new StripeClient(key));
        try
        {
            await _subscriptions.CancelAsync(subscriptionId, cancellationToken: ct);
        }
        catch (StripeException ex) when (AlreadyEnded(ex))
        {
            // Already gone or already cancelled at Stripe: what we wanted.
        }
    }

    public async Task<CheckoutStatus?> GetCheckoutAsync(string sessionId, CancellationToken ct)
    {
        var key = options.Value.StripeSecretKey;
        if (string.IsNullOrWhiteSpace(key)) throw new ApiException(503, "Stripe is not configured on this deployment.");
        _sessions ??= new SessionService(new StripeClient(key));
        try
        {
            var session = await _sessions.GetAsync(sessionId, cancellationToken: ct);
            return new CheckoutStatus(session.PaymentStatus == "paid", session.AmountTotal ?? 0, (session.Currency ?? PlanCatalog.Currency).ToUpperInvariant());
        }
        catch (StripeException ex) when (ex.HttpStatusCode == System.Net.HttpStatusCode.NotFound || ex.StripeError?.Code == "resource_missing")
        {
            return null;
        }
    }

    public async Task<string> CreateCheckoutAsync(CheckoutRequest r, CancellationToken ct)
    {
        var key = options.Value.StripeSecretKey;
        if (string.IsNullOrWhiteSpace(key)) throw new ApiException(503, "Stripe is not configured on this deployment.");
        _sessions ??= new SessionService(new StripeClient(key));

        var metadata = new Dictionary<string, string>(r.Metadata);
        var createOptions = new SessionCreateOptions
        {
            Mode = r.Monthly ? "subscription" : "payment",
            LineItems =
            [
                new SessionLineItemOptions
                {
                    Quantity = 1,
                    PriceData = new SessionLineItemPriceDataOptions
                    {
                        Currency = PlanCatalog.Currency.ToLowerInvariant(),
                        UnitAmount = r.AmountCents,
                        Recurring = r.Monthly ? new SessionLineItemPriceDataRecurringOptions { Interval = "month" } : null,
                        ProductData = new SessionLineItemPriceDataProductDataOptions { Name = r.Name, Description = r.Description, TaxCode = r.TaxCode },
                    },
                },
            ],
            Metadata = metadata,
            // A subscription's own events carry no session, so they need the member on the subscription itself.
            SubscriptionData = r.Monthly ? new SessionSubscriptionDataOptions { Metadata = metadata } : null,
            CustomerEmail = r.CustomerEmail,
            SuccessUrl = r.SuccessUrl,
            CancelUrl = r.CancelUrl,
        };
        // This SDK version has no typed field for it, but the API still takes it.
        for (var i = 0; i < r.PaymentMethodTypes.Count; i++) createOptions.AddExtraParam($"payment_method_types[{i}]", r.PaymentMethodTypes[i]);
        var session = await _sessions.CreateAsync(createOptions, cancellationToken: ct);
        return session.Url ?? throw new InvalidOperationException("Stripe returned a session with no URL.");
    }
}

/// <summary>
/// Applies a verified Stripe event. The event id and its effect are written in one transaction, so a redelivery, or two
/// deliveries at once, applies it once. Payments only record the money relationship: nothing here touches a line or a member's
/// eligibility, so a lapsed subscription never costs anyone their place.
/// </summary>
public sealed class StripeWebhookProcessor(AppDbContext db, TimeProvider time, ILogger<StripeWebhookProcessor> log)
{
    private const string Paid = "paid";
    private const string Canceled = "canceled";

    public async Task ProcessAsync(Event stripeEvent, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.StripeEvents.Add(new StripeEventEntity { Id = stripeEvent.Id, ReceivedAt = time.GetUtcNow() });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Already applied (or being applied by a request that holds the same row): nothing more to do.
            return;
        }

        switch (stripeEvent.Data.Object)
        {
            case Session session when stripeEvent.Type == EventTypes.CheckoutSessionCompleted:
                await RecordPaymentAsync(session, ct);
                break;
            case Subscription sub when stripeEvent.Type is EventTypes.CustomerSubscriptionCreated or EventTypes.CustomerSubscriptionUpdated or EventTypes.CustomerSubscriptionDeleted:
                await RecordSubscriptionAsync(sub, deleted: stripeEvent.Type == EventTypes.CustomerSubscriptionDeleted, new DateTimeOffset(DateTime.SpecifyKind(stripeEvent.Created, DateTimeKind.Utc)), ct);
                break;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private async Task RecordPaymentAsync(Session session, CancellationToken ct)
    {
        var meta = session.Metadata ?? [];
        var kind = meta.GetValueOrDefault("kind");
        if (kind is not ("advert" or "membership"))
        {
            log.LogWarning("Ignoring checkout session {Session}: it was not opened by this API", session.Id);
            return;
        }
        if (await db.Payments.AnyAsync(p => p.StripeSessionId == session.Id, ct)) return;

        var employerId = await ExistingIdAsync(meta.GetValueOrDefault("employerId"), db.Employers.Select(e => e.Id), ct);
        var memberId = await ExistingIdAsync(meta.GetValueOrDefault("memberId"), db.Members.Select(m => m.Id), ct);
        var planId = (kind == "advert" ? meta.GetValueOrDefault("planId") : meta.GetValueOrDefault("plan")) ?? "";
        var paid = session.PaymentStatus == Paid;
        db.Payments.Add(new PaymentEntity
        {
            Id = Guid.NewGuid(),
            Kind = kind,
            StripeSessionId = session.Id,
            AmountCents = session.AmountTotal ?? 0,
            Currency = (session.Currency ?? PlanCatalog.Currency).ToUpperInvariant(),
            Status = session.PaymentStatus ?? "unknown",
            EmployerId = employerId,
            MemberId = memberId,
            PlanId = planId,
            CreatedAt = time.GetUtcNow(),
        });

        if (kind == "advert" && planId == PlanCatalog.Featured && paid && Guid.TryParse(meta.GetValueOrDefault("openingId"), out var openingId))
            await FeatureOpeningAsync(openingId, employerId, ct);
    }

    /// <summary>The id when a row with it exists, else null, so a deleted employer or member never makes the payment itself unrecordable.</summary>
    private static async Task<Guid?> ExistingIdAsync(string? value, IQueryable<Guid> ids, CancellationToken ct) =>
        Guid.TryParse(value, out var id) && await ids.AnyAsync(x => x == id, ct) ? id : null;

    /// <summary>Features the opening for 30 days from now, or from when it stops being featured if it already is. Only its own employer's payment counts.</summary>
    private async Task FeatureOpeningAsync(Guid openingId, Guid? payer, CancellationToken ct)
    {
        var opening = await db.Openings.FirstOrDefaultAsync(o => o.Id == openingId, ct);
        if (opening is null || payer is null || opening.EmployerId != payer)
        {
            log.LogWarning("A featured payment named opening {Opening}, which is missing or not the payer's; it was not featured", openingId);
            return;
        }
        var now = time.GetUtcNow();
        var from = opening.FeaturedUntil is { } current && current > now ? current : now;
        opening.FeaturedUntil = from.AddDays(PlanCatalog.FeaturedDays);
    }

    /// <summary>
    /// First half of the two-int advisory lock key for per-member subscription writes. The two-int form is a separate key space
    /// from the single-bigint locks (4242 worker, 4243 engine, the startup migration lock), so a member id's hash can never collide with them.
    /// </summary>
    private const int SubscriptionLockNamespace = 4244;

    private async Task RecordSubscriptionAsync(Subscription sub, bool deleted, DateTimeOffset at, CancellationToken ct)
    {
        var meta = sub.Metadata ?? [];
        if (!Guid.TryParse(meta.GetValueOrDefault("memberId"), out var memberId)) return;
        var memberPlan = await db.Members.Where(m => m.Id == memberId).Select(m => (MembershipId?)m.Plan).FirstOrDefaultAsync(ct);
        if (memberPlan is null) return;

        // One event per member at a time: two events for a member with no row yet would both try to insert it.
        // The lock is released when this transaction ends, and the loser then reads the winner's committed row.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({SubscriptionLockNamespace}, hashtext({memberId.ToString()}))", ct);

        var row = await db.Subscriptions.FirstOrDefaultAsync(s => s.MemberId == memberId, ct);
        if (row is not null)
        {
            // Stripe does not promise event order: an event older than what the row already reflects is stale, whichever
            // subscription it is about.
            if (row.LastEventAt is { } last && at < last) return;
            // A cancelled subscription stays cancelled, and an old subscription ending must not cancel the one that replaced it.
            if (!deleted && row.StripeSubscriptionId == sub.Id && row.Status == Canceled) return;
            if (deleted && row.StripeSubscriptionId != sub.Id && row.Status != Canceled) return;
        }

        var isNew = row is null;
        if (row is null) db.Subscriptions.Add(row = new SubscriptionEntity { MemberId = memberId });
        row.Plan = Enum.TryParse<MembershipId>(meta.GetValueOrDefault("plan"), ignoreCase: true, out var plan) ? plan
            : isNew ? memberPlan.Value : row.Plan;
        row.StripeCustomerId = sub.CustomerId;
        row.StripeSubscriptionId = sub.Id;
        row.Status = deleted ? Canceled : sub.Status;
        row.LastEventAt = at;
        row.CurrentPeriodEnd = sub.Items?.Data?.Select(i => (DateTime?)i.CurrentPeriodEnd).FirstOrDefault() is { } end
            ? new DateTimeOffset(DateTime.SpecifyKind(end, DateTimeKind.Utc))
            : row.CurrentPeriodEnd;
    }
}
