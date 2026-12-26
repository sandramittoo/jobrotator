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

/// <summary>
/// What a finished Checkout session says about the money: whether it was paid, and how much. <paramref name="Session"/> is
/// Stripe's own record (with the subscription, if it started one), so what was bought can be recorded from it.
/// </summary>
public sealed record CheckoutStatus(bool Paid, long AmountCents, string Currency, Session? Session = null);

/// <summary>Everything the API asks of Stripe. Tests swap it for a fake so nothing calls Stripe.</summary>
public interface IStripeGateway
{
    /// <summary>Whether anything can be bought on this deployment.</summary>
    bool Enabled { get; }

    /// <summary>Whether the key is a test key, so no real money moves and the site can say so.</summary>
    bool TestMode { get; }

    /// <summary>Opens a Checkout session and returns its hosted page URL.</summary>
    Task<string> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct);

    /// <summary>Cancels a subscription at once. One that is already cancelled, or that Stripe does not know, counts as done.</summary>
    Task CancelSubscriptionAsync(string subscriptionId, CancellationToken ct);

    /// <summary>Looks up a Checkout session by id, so the site can confirm a payment without trusting its own URL. Null when Stripe does not know the id.</summary>
    Task<CheckoutStatus?> GetCheckoutAsync(string sessionId, CancellationToken ct);

    /// <summary>Stops a subscription renewing (it runs to the end of the paid month), or lets it renew again. Returns it as it now is.</summary>
    Task<Subscription> SetCancelAtPeriodEndAsync(string subscriptionId, bool cancel, CancellationToken ct);

    /// <summary>Moves a subscription to another plan's price from now on, and lets it renew. Returns it as it now is.</summary>
    Task<Subscription> ChangePlanAsync(string subscriptionId, MembershipId plan, CancellationToken ct);

    /// <summary>Stripe's page for putting a new card on a membership. It comes back to <paramref name="returnUrl"/>.</summary>
    Task<string> CardPageAsync(string customerId, string subscriptionId, string returnUrl, CancellationToken ct);

    /// <summary>Whether members can be paid into their own bank accounts here.</summary>
    bool PayoutsEnabled { get; }

    /// <summary>Opens a Stripe account a member can be paid into, and returns its id. Asking twice gives the same one.</summary>
    /// <param name="replaces">An earlier account that Stripe no longer knows, so a new one is made.</param>
    Task<string> CreatePayoutAccountAsync(Guid memberId, string email, string? replaces, CancellationToken ct);

    /// <summary>Null when Stripe does not know the account.</summary>
    Task<PayoutAccount?> GetPayoutAccountAsync(string accountId, CancellationToken ct);

    /// <summary>Stripe's page for entering who they are and where to pay them. It works once and for a few minutes.</summary>
    Task<string> PayoutSetupAsync(string accountId, string doneUrl, string againUrl, CancellationToken ct);

    /// <summary>Stripe's page for a finished account: what has been paid, and changing the bank details.</summary>
    Task<string> PayoutDashboardAsync(string accountId, CancellationToken ct);

    /// <summary>Moves what a company paid for a buyout, all of it, to the member's account. Returns the transfer's id. Asking twice moves it once.</summary>
    Task<string> SendBuyoutAsync(Guid buyoutId, string sessionId, string accountId, CancellationToken ct);
}

/// <summary>A member's Stripe account as they need to see it.</summary>
/// <param name="Ready">Stripe has all it needs, so money can be sent to it.</param>
/// <param name="Submitted">They finished the form. When it is not ready as well, Stripe is still checking or wants more.</param>
/// <param name="Bank">The bank's name, with the last digits of the account in <paramref name="Last4"/>.</param>
public sealed record PayoutAccount(bool Ready, bool Submitted, string? Bank, string? Last4);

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

    public bool Enabled => false;

    public bool TestMode => false;

    public Task<string> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct) => throw new ApiException(503, Message);

    public Task CancelSubscriptionAsync(string subscriptionId, CancellationToken ct) => Task.CompletedTask;

    public Task<CheckoutStatus?> GetCheckoutAsync(string sessionId, CancellationToken ct) => throw new ApiException(503, Message);

    public Task<Subscription> SetCancelAtPeriodEndAsync(string subscriptionId, bool cancel, CancellationToken ct) => throw new ApiException(503, Message);

    public Task<Subscription> ChangePlanAsync(string subscriptionId, MembershipId plan, CancellationToken ct) => throw new ApiException(503, Message);

    public Task<string> CardPageAsync(string customerId, string subscriptionId, string returnUrl, CancellationToken ct) => throw new ApiException(503, Message);

    public bool PayoutsEnabled => false;

    public Task<string> CreatePayoutAccountAsync(Guid memberId, string email, string? replaces, CancellationToken ct) => throw new ApiException(503, Message);

    public Task<PayoutAccount?> GetPayoutAccountAsync(string accountId, CancellationToken ct) => throw new ApiException(503, Message);

    public Task<string> PayoutSetupAsync(string accountId, string doneUrl, string againUrl, CancellationToken ct) => throw new ApiException(503, Message);

    public Task<string> PayoutDashboardAsync(string accountId, CancellationToken ct) => throw new ApiException(503, Message);

    public Task<string> SendBuyoutAsync(Guid buyoutId, string sessionId, string accountId, CancellationToken ct) => throw new ApiException(503, Message);
}

/// <summary>Talks to Stripe with STRIPE_SECRET_KEY. The client is built on first use, so the key is only needed when a session is opened.</summary>
public sealed class StripeGateway(IOptions<AppOptions> options, IHostEnvironment env) : IStripeGateway
{
    private StripeClient? _client;

    public bool Enabled => !string.IsNullOrWhiteSpace(options.Value.StripeSecretKey);

    public bool TestMode => options.Value.StripeSecretKey?.Contains("_test_", StringComparison.Ordinal) == true;

    private StripeClient Client()
    {
        var key = options.Value.StripeSecretKey;
        if (string.IsNullOrWhiteSpace(key)) throw new ApiException(503, "Stripe is not configured on this deployment.");
        var standIn = env.IsDevelopment() && !string.IsNullOrWhiteSpace(options.Value.StripeApiBase) ? options.Value.StripeApiBase : null;
        return _client ??= standIn is null ? new StripeClient(key) : new StripeClient(key, apiBase: standIn);
    }

    /// <summary>Stripe answers 404 / resource_missing for an unknown subscription, and 400 "A canceled subscription can only update..." for one already cancelled.</summary>
    private static bool AlreadyEnded(StripeException ex) =>
        ex.HttpStatusCode == System.Net.HttpStatusCode.NotFound
        || ex.StripeError?.Code == "resource_missing"
        || (ex.StripeError?.Message ?? ex.Message).Contains("canceled subscription", StringComparison.OrdinalIgnoreCase)
        || (ex.StripeError?.Message ?? ex.Message).Contains("already canceled", StringComparison.OrdinalIgnoreCase);

    public async Task CancelSubscriptionAsync(string subscriptionId, CancellationToken ct)
    {
        var subscriptions = new SubscriptionService(Client());
        try
        {
            await subscriptions.CancelAsync(subscriptionId, cancellationToken: ct);
        }
        catch (StripeException ex) when (AlreadyEnded(ex))
        {
            // Already gone or already cancelled at Stripe: what we wanted.
        }
    }

    public async Task<CheckoutStatus?> GetCheckoutAsync(string sessionId, CancellationToken ct)
    {
        var sessions = new SessionService(Client());
        try
        {
            var session = await sessions.GetAsync(sessionId, new SessionGetOptions { Expand = ["subscription"] }, cancellationToken: ct);
            return new CheckoutStatus(session.PaymentStatus == "paid", session.AmountTotal ?? 0, (session.Currency ?? PlanCatalog.Currency).ToUpperInvariant(), session);
        }
        catch (StripeException ex) when (ex.HttpStatusCode == System.Net.HttpStatusCode.NotFound || ex.StripeError?.Code == "resource_missing")
        {
            return null;
        }
    }

    public async Task<Subscription> SetCancelAtPeriodEndAsync(string subscriptionId, bool cancel, CancellationToken ct) =>
        await new SubscriptionService(Client()).UpdateAsync(subscriptionId, new SubscriptionUpdateOptions { CancelAtPeriodEnd = cancel }, cancellationToken: ct);

    public async Task<Subscription> ChangePlanAsync(string subscriptionId, MembershipId plan, CancellationToken ct)
    {
        var subscriptions = new SubscriptionService(Client());
        var current = await subscriptions.GetAsync(subscriptionId, cancellationToken: ct);
        // Checkout makes a product from the name it is given; a price added to a subscription needs one that already exists.
        var product = await new ProductService(Client()).CreateAsync(new ProductCreateOptions
        {
            Name = $"Job Rotator: {PlanCatalog.MembershipName(plan)} membership",
            Description = PlanCatalog.MembershipWho(plan),
        }, cancellationToken: ct);
        return await subscriptions.UpdateAsync(subscriptionId, new SubscriptionUpdateOptions
        {
            CancelAtPeriodEnd = false,
            Items =
            [
                new SubscriptionItemOptions
                {
                    Id = current.Items.Data[0].Id,
                    PriceData = new SubscriptionItemPriceDataOptions
                    {
                        Currency = PlanCatalog.Currency.ToLowerInvariant(),
                        Product = product.Id,
                        UnitAmount = PlanCatalog.MembershipCents(plan),
                        Recurring = new SubscriptionItemPriceDataRecurringOptions { Interval = "month" },
                    },
                },
            ],
            // The site says the new price starts with the next bill. Stripe's default would add a part-month charge to that bill.
            ProrationBehavior = "none",
            // Stripe merges metadata, so the member id stays; webhooks read the plan from here.
            Metadata = new Dictionary<string, string> { ["plan"] = plan.ToString().ToLowerInvariant() },
        }, cancellationToken: ct);
    }

    public async Task<string> CreateCheckoutAsync(CheckoutRequest r, CancellationToken ct)
    {
        var sessions = new SessionService(Client());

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
            AllowedPaymentMethodTypes = [.. r.PaymentMethodTypes],
            // Off whatever the account's default: with it Stripe becomes the seller, takes an extra fee and decides the payment methods.
            ManagedPayments = new SessionManagedPaymentsOptions { Enabled = false },
            // The site quotes Canadian dollars, so that is what everyone is asked for, wherever they are.
            AdaptivePricing = new SessionAdaptivePricingOptions { Enabled = false },
            BrandingSettings = new SessionBrandingSettingsOptions { DisplayName = "Job Rotator", ButtonColor = "#1b3a9a" },
        };
        var session = await sessions.CreateAsync(createOptions, cancellationToken: ct);
        return session.Url ?? throw new InvalidOperationException("Stripe returned a session with no URL.");
    }

    public async Task<string> CardPageAsync(string customerId, string subscriptionId, string returnUrl, CancellationToken ct)
    {
        // Checkout puts the card on the subscription, which beats the customer's own default. That page changes the default, so
        // the membership has to follow the default or it would go on charging the old card.
        var subscriptions = new SubscriptionService(Client());
        if ((await subscriptions.GetAsync(subscriptionId, cancellationToken: ct)).DefaultPaymentMethodId is { Length: > 0 } card)
        {
            await new CustomerService(Client()).UpdateAsync(customerId, new CustomerUpdateOptions
            {
                InvoiceSettings = new CustomerInvoiceSettingsOptions { DefaultPaymentMethod = card },
            }, cancellationToken: ct);
            await subscriptions.UpdateAsync(subscriptionId, new SubscriptionUpdateOptions { DefaultPaymentMethod = "" }, cancellationToken: ct);
        }

        // The page needs a saved set-up. Ours only changes the card and lists invoices: plans and cancelling stay on the site.
        var setups = new Stripe.BillingPortal.ConfigurationService(Client());
        var setup = (await setups.ListAsync(new Stripe.BillingPortal.ConfigurationListOptions { Active = true, Limit = 100 }, cancellationToken: ct))
            .FirstOrDefault(c => c.Metadata?.GetValueOrDefault("app") == PortalTag)
            ?? await setups.CreateAsync(new Stripe.BillingPortal.ConfigurationCreateOptions
            {
                Name = "Job Rotator memberships",
                BusinessProfile = new Stripe.BillingPortal.ConfigurationBusinessProfileOptions { Headline = "Job Rotator membership" },
                Features = new Stripe.BillingPortal.ConfigurationFeaturesOptions
                {
                    PaymentMethodUpdate = new Stripe.BillingPortal.ConfigurationFeaturesPaymentMethodUpdateOptions { Enabled = true },
                    InvoiceHistory = new Stripe.BillingPortal.ConfigurationFeaturesInvoiceHistoryOptions { Enabled = true },
                },
                Metadata = new Dictionary<string, string> { ["app"] = PortalTag },
            }, new RequestOptions { IdempotencyKey = $"{PortalTag}-portal-1" }, ct);
        var session = await new Stripe.BillingPortal.SessionService(Client()).CreateAsync(
            new Stripe.BillingPortal.SessionCreateOptions { Customer = customerId, Configuration = setup.Id, ReturnUrl = returnUrl }, cancellationToken: ct);
        return session.Url;
    }

    private const string PortalTag = "jobrotator";

    public bool PayoutsEnabled => Enabled && options.Value.StripePayouts;

    public async Task<string> CreatePayoutAccountAsync(Guid memberId, string email, string? replaces, CancellationToken ct)
    {
        var account = await new AccountService(Client()).CreateAsync(new AccountCreateOptions
        {
            // Express: Stripe asks for and keeps their identity and bank details, on its own pages.
            Type = "express",
            Country = "CA",
            Email = email,
            BusinessType = "individual",
            BusinessProfile = new AccountBusinessProfileOptions { ProductDescription = "Work placements through Job Rotator" },
            Capabilities = new AccountCapabilitiesOptions { Transfers = new AccountCapabilitiesTransfersOptions { Requested = true } },
            Metadata = new Dictionary<string, string> { ["memberId"] = memberId.ToString() },
        }, new RequestOptions { IdempotencyKey = $"payout-account-{memberId}-{replaces ?? "first"}" }, ct);
        return account.Id;
    }

    public async Task<PayoutAccount?> GetPayoutAccountAsync(string accountId, CancellationToken ct)
    {
        try
        {
            var a = await new AccountService(Client()).GetAsync(accountId, cancellationToken: ct);
            var bank = a.ExternalAccounts?.Data.OfType<BankAccount>().FirstOrDefault();
            var card = bank is null ? a.ExternalAccounts?.Data.OfType<Card>().FirstOrDefault() : null;
            return new PayoutAccount(a.Capabilities?.Transfers == "active" && a.PayoutsEnabled, a.DetailsSubmitted, bank?.BankName ?? card?.Brand, bank?.Last4 ?? card?.Last4);
        }
        // Stripe answers 403 for an account that belongs to someone else or is gone, and 404 for one that never was.
        catch (StripeException ex) when (ex.HttpStatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Forbidden)
        {
            return null;
        }
    }

    public async Task<string> PayoutSetupAsync(string accountId, string doneUrl, string againUrl, CancellationToken ct) =>
        (await new AccountLinkService(Client()).CreateAsync(
            new AccountLinkCreateOptions { Account = accountId, Type = "account_onboarding", ReturnUrl = doneUrl, RefreshUrl = againUrl }, cancellationToken: ct)).Url;

    public async Task<string> PayoutDashboardAsync(string accountId, CancellationToken ct) =>
        (await new AccountLoginLinkService(Client()).CreateAsync(accountId, cancellationToken: ct)).Url;

    public async Task<string> SendBuyoutAsync(Guid buyoutId, string sessionId, string accountId, CancellationToken ct)
    {
        var session = await new SessionService(Client()).GetAsync(
            sessionId, new SessionGetOptions { Expand = ["payment_intent.latest_charge.balance_transaction"] }, cancellationToken: ct);
        var charge = session.PaymentIntent?.LatestCharge ?? throw new InvalidOperationException($"Session {sessionId} has no charge.");
        if (charge.AmountRefunded > 0 || charge.Disputed)
            throw ApiException.Conflict("There is a problem with the company's payment. Please contact us and we will sort it out.");
        var settled = charge.BalanceTransaction ?? throw new InvalidOperationException($"Charge {charge.Id} has not settled.");
        var transfer = await new TransferService(Client()).CreateAsync(new TransferCreateOptions
        {
            // Before Stripe's fee, which Job Rotator pays: the member gets every dollar. In the currency it settled in, which a transfer has to match.
            Amount = settled.Amount,
            Currency = settled.Currency,
            Destination = accountId,
            // Tied to the company's own payment: it can go before that payment clears, and Stripe refuses to send more than was paid.
            SourceTransaction = charge.Id,
            Description = "Contract buyout from Job Rotator",
            Metadata = new Dictionary<string, string> { ["buyoutId"] = buyoutId.ToString() },
        }, new RequestOptions { IdempotencyKey = $"buyout-{buyoutId}-{accountId}" }, ct);
        return transfer.Id;
    }
}

/// <summary>
/// Records what Stripe says was paid, from a verified webhook or from a session looked up at Stripe when the buyer comes back.
/// Whichever arrives first records it and the other finds it done, so the site never waits on a webhook. The event id and its
/// effect are written in one transaction, so a redelivery, or two deliveries at once, applies it once. Payments only record the money relationship: nothing here touches a line or a member's
/// eligibility, so a lapsed subscription never costs anyone their place.
/// </summary>
public sealed class StripeWebhookProcessor(
    AppDbContext db, TimeProvider time, IStripeGateway stripe, IMailer mailer, IOptions<AppOptions> options, ILogger<StripeWebhookProcessor> log)
{
    private const string Paid = "paid";
    public const string Canceled = "canceled";

    /// <summary>A subscription that still charges, or still tries to: a member with one must not be sold a second.</summary>
    public static bool Live(string status) => status is "active" or "trialing" or "past_due" or "unpaid";

    /// <summary>Things to do once the records are saved: emails, and ending a subscription that a newer one replaced.</summary>
    private readonly List<Func<CancellationToken, Task>> _after = [];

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
            case Invoice invoice when stripeEvent.Type == EventTypes.InvoicePaid:
                await RecordRenewalAsync(invoice, ct);
                break;
            case Subscription sub when stripeEvent.Type is EventTypes.CustomerSubscriptionCreated or EventTypes.CustomerSubscriptionUpdated or EventTypes.CustomerSubscriptionDeleted:
                await RecordSubscriptionAsync(sub, deleted: stripeEvent.Type == EventTypes.CustomerSubscriptionDeleted, new DateTimeOffset(DateTime.SpecifyKind(stripeEvent.Created, DateTimeKind.Utc)), ct);
                break;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await FinishAsync(ct);
    }

    /// <summary>
    /// Records a session just looked up at Stripe, as its webhook would. Safe to call for any session and any number of times:
    /// one that is unpaid, or was not opened by this API, or is already recorded, changes nothing.
    /// </summary>
    public async Task ConfirmAsync(Session session, CancellationToken ct)
    {
        if (session.PaymentStatus != Paid || session.Metadata?.ContainsKey("kind") != true) return;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await RecordPaymentAsync(session, ct);
        if (session.Subscription is { } sub) await RecordSubscriptionAsync(sub, deleted: sub.Status == Canceled, Now(), ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await FinishAsync(ct);
    }

    /// <summary>Records a subscription as Stripe just returned it, after this API changed it.</summary>
    public async Task ApplyAsync(Subscription sub, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await RecordSubscriptionAsync(sub, deleted: sub.Status == Canceled, Now(), ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await FinishAsync(ct);
    }

    /// <summary>Now in whole seconds, which is how Stripe dates its events, so an event in this same second is not taken for an older one.</summary>
    private DateTimeOffset Now() => DateTimeOffset.FromUnixTimeSeconds(time.GetUtcNow().ToUnixTimeSeconds());

    /// <summary>None of this may undo a recorded payment, so a failure is logged and the rest still runs.</summary>
    private async Task FinishAsync(CancellationToken ct)
    {
        foreach (var step in _after)
        {
            try
            {
                await step(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "A step after recording a payment failed");
            }
        }
        _after.Clear();
    }

    /// <summary>First half of the lock key for one Stripe payment; see <see cref="SubscriptionLockNamespace"/>.</summary>
    private const int PaymentLockNamespace = 4245;

    /// <summary>One writer per payment: the webhook and the returning buyer can arrive together, and only the first may record it.</summary>
    private async Task<bool> AlreadyRecordedAsync(string stripeId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({PaymentLockNamespace}, hashtext({stripeId}))", ct);
        return await db.Payments.AnyAsync(p => p.StripeSessionId == stripeId, ct);
    }

    /// <summary>A membership's second and later months. The first month is the Checkout session, already recorded from there.</summary>
    private async Task RecordRenewalAsync(Invoice invoice, CancellationToken ct)
    {
        if (invoice.BillingReason != "subscription_cycle" || invoice.AmountPaid <= 0) return;
        var meta = invoice.Parent?.SubscriptionDetails?.Metadata ?? [];
        if (meta.GetValueOrDefault("kind") != "membership" || await AlreadyRecordedAsync(invoice.Id, ct)) return;
        db.Payments.Add(new PaymentEntity
        {
            Id = Guid.NewGuid(),
            Kind = "membership",
            StripeSessionId = invoice.Id,
            AmountCents = invoice.AmountPaid,
            Currency = (invoice.Currency ?? PlanCatalog.Currency).ToUpperInvariant(),
            Status = Paid,
            MemberId = await ExistingIdAsync(meta.GetValueOrDefault("memberId"), db.Members.Select(m => m.Id), ct),
            PlanId = meta.GetValueOrDefault("plan") ?? "",
            CreatedAt = time.GetUtcNow(),
        });
    }

    private async Task RecordPaymentAsync(Session session, CancellationToken ct)
    {
        var meta = session.Metadata ?? [];
        var kind = meta.GetValueOrDefault("kind");
        if (kind is not ("advert" or "membership" or "buyout"))
        {
            log.LogWarning("Ignoring checkout session {Session}: it was not opened by this API", session.Id);
            return;
        }
        if (await AlreadyRecordedAsync(session.Id, ct)) return;

        var employerId = await ExistingIdAsync(meta.GetValueOrDefault("employerId"), db.Employers.Select(e => e.Id), ct);
        var memberId = await ExistingIdAsync(meta.GetValueOrDefault("memberId"), db.Members.Select(m => m.Id), ct);
        var planId = kind switch { "advert" => meta.GetValueOrDefault("planId"), "membership" => meta.GetValueOrDefault("plan"), _ => "buyout" } ?? "";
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
        if (kind == "buyout" && paid && Guid.TryParse(meta.GetValueOrDefault("buyoutId"), out var buyoutId))
            await FundBuyoutAsync(buyoutId, employerId, ct);
        if (kind == "advert" && paid) TellAboutAdvert(session, planId, meta.ContainsKey("openingId"));
    }

    /// <summary>The company has paid what it promised. Only its own payment for its own buyout counts, and only the first.</summary>
    private async Task FundBuyoutAsync(Guid buyoutId, Guid? payer, CancellationToken ct)
    {
        var buyout = await db.Buyouts.FirstOrDefaultAsync(b => b.Id == buyoutId, ct);
        if (buyout is null || payer is null || buyout.EmployerId != payer)
        {
            log.LogWarning("A payment named buyout {Buyout}, which is missing or not the payer's; it was not marked as funded", buyoutId);
            return;
        }
        if (buyout.FundedAt is not null) log.LogWarning("Buyout {Buyout} was paid for twice; the second payment should be refunded", buyoutId);
        else if (stripe.PayoutsEnabled) TellAboutBuyout(buyout);
        buyout.FundedAt ??= time.GetUtcNow();
    }

    /// <summary>The member can now send the money to their bank account, so they hear about it once it is saved.</summary>
    private void TellAboutBuyout(BuyoutEntity buyout) => _after.Add(async ct =>
    {
        var to = await (from m in db.Members.AsNoTracking()
                        where m.Id == buyout.MemberId
                        from e in db.Employers.AsNoTracking()
                        where e.Id == buyout.EmployerId
                        select new { m.Email, m.Name, Employer = e.Name }).SingleOrDefaultAsync(ct);
        if (to is not null) await mailer.SendAsync(MailTemplates.BuyoutFunded(to.Email, to.Name, to.Employer, buyout.AmountCents, options.Value.SiteUrl), ct);
    });

    /// <summary>
    /// Someone bought an advert with no opening behind it yet, so a person has to set it up: the team is told who paid, and the
    /// buyer is told what happens next. An advert for an opening is already in place, so only the team hears of it.
    /// </summary>
    private void TellAboutAdvert(Session session, string planId, bool forOpening)
    {
        var plan = PlanCatalog.FindAdvert(planId);
        var buyer = session.CustomerDetails?.Email ?? session.CustomerEmail;
        var amount = MailTemplates.Money(session.AmountTotal ?? 0);
        if (options.Value.ContactInbox is { Length: > 0 } inbox)
            _after.Add(ct => mailer.SendAsync(MailTemplates.TeamNotification($"Advert paid: {plan?.Name ?? planId}",
                [("Package", plan?.Name ?? planId), ("Paid", amount), ("Buyer", session.CustomerDetails?.Name), ("Email", buyer),
                 ("Next step", forOpening ? "Nothing: the opening is already featured." : "Email the buyer to set up the listing.")], buyer) with { To = [inbox] }, ct));
        if (!forOpening && !string.IsNullOrWhiteSpace(buyer))
            _after.Add(ct => mailer.SendAsync(MailTemplates.AdvertPaid(buyer, session.CustomerDetails?.Name, plan?.Name ?? planId, amount, options.Value.SiteUrl), ct));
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

    /// <summary>The month's payment failed. Nobody loses their place over it, but they should know.</summary>
    private async Task TellAboutFailedPaymentAsync(Guid memberId, CancellationToken ct)
    {
        var to = await db.Members.AsNoTracking().Where(m => m.Id == memberId).Select(m => new { m.Name, m.Email }).FirstOrDefaultAsync(ct);
        if (to is not null) await mailer.SendAsync(MailTemplates.PaymentFailed(to.Email, to.Name, options.Value.SiteUrl), ct);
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

        // Paid twice, from two tabs say: the newer one is kept and the older must stop charging.
        if (!deleted && row?.StripeSubscriptionId is { } older && older != sub.Id && Live(row.Status) && Live(sub.Status))
        {
            log.LogWarning("Member {Member} started a second subscription; ending the first", memberId);
            _after.Add(token => stripe.CancelSubscriptionAsync(older, token));
        }

        // Told once, as it goes from paid to not: Stripe tries the card again by itself over the next days.
        if (!deleted && sub.Status is ("past_due" or "unpaid") && row?.StripeSubscriptionId == sub.Id && row.Status is ("active" or "trialing"))
            _after.Add(token => TellAboutFailedPaymentAsync(memberId, token));

        var isNew = row is null;
        if (row is null) db.Subscriptions.Add(row = new SubscriptionEntity { MemberId = memberId });
        row.Plan = Enum.TryParse<MembershipId>(meta.GetValueOrDefault("plan"), ignoreCase: true, out var plan) ? plan
            : isNew ? memberPlan.Value : row.Plan;
        row.StripeCustomerId = sub.CustomerId;
        row.StripeSubscriptionId = sub.Id;
        row.Status = deleted ? Canceled : sub.Status;
        // Newer Stripe versions say when it will end instead of raising the flag.
        row.CancelAtPeriodEnd = !deleted && (sub.CancelAtPeriodEnd || sub.CancelAt is not null);
        row.LastEventAt = at;
        row.CurrentPeriodEnd = sub.Items?.Data?.Select(i => (DateTime?)i.CurrentPeriodEnd).FirstOrDefault() is { } end
            ? new DateTimeOffset(DateTime.SpecifyKind(end, DateTimeKind.Utc))
            : row.CurrentPeriodEnd;
    }
}
