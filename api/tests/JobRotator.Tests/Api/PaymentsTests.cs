using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Services;
using JobRotator.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace JobRotator.Tests.Api;

[Collection(PostgresFixture.Collection)]
public class PaymentsTests(ApiFactory factory, PostgresFixture postgres) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly Guid Acme = Fixtures.Id(200);
    private static readonly Guid Rival = Fixtures.Id(201);
    private static readonly Guid AcmeOpening = Fixtures.Id(110);
    private static readonly Guid RivalOpening = Fixtures.Id(111);
    private static readonly Guid Ada = Fixtures.Id(1);
    private static readonly Guid Vera = Fixtures.Id(2);
    private static readonly Guid Line = Fixtures.Id(120);

    public async ValueTask InitializeAsync()
    {
        await postgres.ResetAsync();
        factory.Stripe.Clear();
        await SeedAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient As(string clerkId) => factory.CreateClient().SignedInAs(clerkId);

    private static async Task<JsonElement> Body(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct)).RootElement;

    private AppDbContext NewDb() => factory.Services.CreateScope().ServiceProvider.GetRequiredService<AppDbContext>();

    /// <summary>Two employers with an opening each, Ada (standard plan) waiting in a line, and Vera on the free volunteer plan.</summary>
    private async Task SeedAsync()
    {
        await using var db = NewDb();
        foreach (var (id, name) in new[] { (Acme, "Acme Kitchen"), (Rival, "Rival Kitchen") })
            db.Employers.Add(new EmployerEntity { Id = id, Name = name, Contact = "Boss", Email = $"{name[..4]}@example.test", Location = Location.Toronto, Joined = Fixtures.Now });
        foreach (var (id, employer) in new[] { (AcmeOpening, Acme), (RivalOpening, Rival), (Line, Acme) })
            db.Openings.Add(new OpeningEntity
            {
                Id = id,
                EmployerId = employer,
                Title = "Line cook cover",
                Field = Category.Culinary,
                Kind = WorkKind.Cover,
                Location = Location.Toronto,
                Workplace = Workplace.OnSite,
                Hours = OpeningHours.Full,
                Start = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10),
                Spots = 1,
                Status = OpeningStatus.Open,
                Posted = Fixtures.Now,
                Origin = Origin.Posted,
                PayAmount = 2000,
                PayPeriod = PayPeriod.Hour,
            });
        foreach (var (id, name, plan) in new[] { (Ada, "Ada Member", MembershipId.Standard), (Vera, "Vera Member", MembershipId.Volunteer) })
            db.Members.Add(new MemberEntity
            {
                // Finished joining: signed, with a confirmed number of their own.
                AgreementVersion = SampleAgreement.Version,
                AgreementName = "Test Member",
                AgreementSignedAt = Fixtures.Now,
                PhoneE164 = TestJoining.NextE164(),
                PhoneVerifiedAt = Fixtures.Now,
                Id = id,
                Name = name,
                Email = $"{name[..3].ToLowerInvariant()}@example.test",
                Location = Location.Toronto,
                Kinds = [WorkKind.Cover],
                Hours = Hours.Either,
                AvailableFrom = Fixtures.Today,
                Plan = plan,
                Status = MemberStatus.Available,
                Joined = Fixtures.Now,
                Skills = [new MemberSkillEntity { Rank = 0, Field = Category.Culinary, Title = "Line cook", Years = 3 }],
            });
        db.QueueEntries.Add(new QueueEntryEntity { OpeningId = Line, MemberId = Ada, Tier = 0, SameCity = true, State = QueueState.Waiting, Position = 3 });
        foreach (var (clerk, role, member, employer) in new (string, Role, Guid?, Guid?)[]
                 { ("user_acme", Role.Employer, null, Acme), ("user_rival", Role.Employer, null, Rival), ("user_ada", Role.Member, Ada, null), ("user_vera", Role.Member, Vera, null), ("user_root", Role.Admin, null, null) })
            db.Accounts.Add(new AccountEntity { ClerkUserId = clerk, Role = role, MemberId = member, EmployerId = employer, CreatedAt = Fixtures.Now });
        await db.SaveChangesAsync(Ct);
    }

    // ---- webhook helpers: Stripe signs "{t}.{payload}" with HMAC-SHA256 and sends t=..,v1=.. ----

    private static string Signature(string payload, string secret, long? at = null)
    {
        var t = (at ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds()).ToString(CultureInfo.InvariantCulture);
        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{t}.{payload}"));
        return $"t={t},v1={Convert.ToHexStringLower(mac)}";
    }

    private async Task<HttpResponseMessage> Hook(string payload, string? signature = null, HttpClient? client = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/v1/webhooks/stripe") { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        if (signature != "none") req.Headers.Add("Stripe-Signature", signature ?? Signature(payload, ApiFactory.StripeWebhookSecret));
        return await (client ?? factory.CreateClient()).SendAsync(req, Ct);
    }

    private static string Event(string id, string type, object obj, long? created = null) => JsonSerializer.Serialize(new
    {
        id,
        @object = "event",
        type,
        created = created ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        livemode = false,
        data = new { @object = obj },
    });

    private static string Session(string eventId, string sessionId, string plan, long amount, string? openingId = null, Guid? employerId = null, string payment = "paid") =>
        Event(eventId, "checkout.session.completed", new
        {
            id = sessionId,
            @object = "checkout.session",
            mode = "payment",
            payment_status = payment,
            amount_total = amount,
            currency = "cad",
            metadata = new Dictionary<string, string?>
            {
                ["kind"] = "advert",
                ["planId"] = plan,
                ["openingId"] = openingId,
                ["employerId"] = employerId?.ToString(),
            }.Where(kv => kv.Value is not null).ToDictionary(kv => kv.Key, kv => kv.Value),
        });

    private static string Subscription(string eventId, string type, string status, Guid member, string subId = "sub_1", string? plan = "standard", long? created = null) =>
        Event(eventId, type, new
        {
            id = subId,
            @object = "subscription",
            status,
            customer = "cus_1",
            metadata = new Dictionary<string, string?> { ["kind"] = "membership", ["memberId"] = member.ToString(), ["plan"] = plan }.Where(kv => kv.Value is not null).ToDictionary(kv => kv.Key, kv => kv.Value),
            items = new { @object = "list", data = new[] { new { id = "si_1", @object = "subscription_item", current_period_end = 1_798_000_000L } } },
        }, created);

    private async Task<List<PaymentEntity>> Payments()
    {
        await using var db = NewDb();
        return await db.Payments.AsNoTracking().ToListAsync(Ct);
    }

    // ---- payments not set up ----

    /// <summary>The same app with the disabled gateway and no Stripe webhook secret, as a deployment with no Stripe keys runs.</summary>
    private WebApplicationFactory<Program> PaymentsOff() => factory.WithWebHostBuilder(b =>
    {
        b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?> { ["STRIPE_WEBHOOK_SECRET"] = "" }));
        b.ConfigureServices(s => s.AddSingleton<IStripeGateway, DisabledStripeGateway>());
    });

    private static async Task AssertNotSetUp(HttpResponseMessage res)
    {
        Assert.Equal(HttpStatusCode.ServiceUnavailable, res.StatusCode);
        var body = await Body(res);
        Assert.Equal("Payments are not set up yet.", body.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Checkout_endpoints_answer_503_when_payments_are_not_set_up()
    {
        using var off = PaymentsOff();

        await AssertNotSetUp(await off.CreateClient().PostAsJsonAsync("/v1/checkout/advert", new { planId = "standard" }, Ct));
        await AssertNotSetUp(await off.CreateClient().SignedInAs("user_acme").PostAsJsonAsync("/v1/checkout/advert", new { planId = "featured", openingId = AcmeOpening }, Ct));
        await AssertNotSetUp(await off.CreateClient().SignedInAs("user_ada").PostAsync("/v1/me/subscription/checkout", null, Ct));
    }

    [Fact]
    public async Task The_stripe_webhook_answers_503_when_payments_are_not_set_up()
    {
        using var off = PaymentsOff();
        var payload = Session("evt_off", "cs_off", "standard", 9900);

        await AssertNotSetUp(await Hook(payload, client: off.CreateClient()));
    }

    // ---- webhook ----

    [Fact]
    public async Task Webhook_with_bad_signature_is_400()
    {
        var payload = Session("evt_bad", "cs_bad", "featured", 24900, AcmeOpening.ToString(), Acme);
        var staleAt = DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeSeconds();

        foreach (var signature in new[] { "none", "t=1,v1=deadbeef", Signature(payload, "whsec_wrong"), Signature(payload, ApiFactory.StripeWebhookSecret, staleAt), Signature(payload + " ", ApiFactory.StripeWebhookSecret) })
        {
            var res = await Hook(payload, signature);
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
            var body = await Body(res);
            Assert.False(body.GetProperty("ok").GetBoolean());
            Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("message").GetString()));
        }

        Assert.Empty(await Payments());
        await using var db = NewDb();
        Assert.Empty(await db.StripeEvents.ToListAsync(Ct));
        Assert.Null((await db.Openings.AsNoTracking().SingleAsync(o => o.Id == AcmeOpening, Ct)).FeaturedUntil);
    }

    [Fact]
    public async Task Webhook_is_idempotent()
    {
        var payload = Session("evt_once", "cs_once", "standard", 9900, employerId: Acme);

        Assert.Equal(HttpStatusCode.OK, (await Hook(payload)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Hook(payload)).StatusCode);

        var rows = await Payments();
        var row = Assert.Single(rows);
        Assert.Equal(("advert", "cs_once", 9900L, "CAD", "standard", Acme), (row.Kind, row.StripeSessionId, row.AmountCents, row.Currency, row.PlanId, row.EmployerId));
        Assert.Equal("paid", row.Status);
        await using var db = NewDb();
        Assert.Equal("evt_once", Assert.Single(await db.StripeEvents.ToListAsync(Ct)).Id);
    }

    [Fact]
    public async Task Webhook_is_idempotent_when_the_same_event_arrives_at_once()
    {
        var payload = Session("evt_race", "cs_race", "featured", 24900, AcmeOpening.ToString(), Acme);
        var client = factory.CreateClient();

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Hook(payload, client: client)));

        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Single(await Payments());
        await using var db = NewDb();
        Assert.Single(await db.StripeEvents.ToListAsync(Ct));
    }

    [Fact]
    public async Task Featured_payment_features_the_opening()
    {
        var before = DateTimeOffset.UtcNow;
        Assert.Equal(HttpStatusCode.OK, (await Hook(Session("evt_f", "cs_f", "featured", 24900, AcmeOpening.ToString(), Acme))).StatusCode);

        await using var db = NewDb();
        var until = (await db.Openings.AsNoTracking().SingleAsync(o => o.Id == AcmeOpening, Ct)).FeaturedUntil;
        Assert.NotNull(until);
        Assert.InRange(until.Value, before.AddDays(30), DateTimeOffset.UtcNow.AddDays(30));
        Assert.Null((await db.Openings.AsNoTracking().SingleAsync(o => o.Id == RivalOpening, Ct)).FeaturedUntil);
        Assert.Equal(24900, (await Payments()).Single().AmountCents);
    }

    [Fact]
    public async Task Featured_payment_does_not_feature_an_opening_the_payer_does_not_own_or_that_is_unpaid_or_standard()
    {
        Assert.Equal(HttpStatusCode.OK, (await Hook(Session("evt_x1", "cs_x1", "featured", 24900, RivalOpening.ToString(), Acme))).StatusCode);   // not Acme's
        Assert.Equal(HttpStatusCode.OK, (await Hook(Session("evt_x2", "cs_x2", "featured", 24900, Guid.NewGuid().ToString(), Acme))).StatusCode); // no such opening
        Assert.Equal(HttpStatusCode.OK, (await Hook(Session("evt_x3", "cs_x3", "featured", 24900, AcmeOpening.ToString(), Acme, payment: "unpaid"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Hook(Session("evt_x4", "cs_x4", "standard", 9900, AcmeOpening.ToString(), Acme))).StatusCode);

        await using var db = NewDb();
        Assert.All(await db.Openings.AsNoTracking().ToListAsync(Ct), o => Assert.Null(o.FeaturedUntil));
        Assert.Equal(4, (await Payments()).Count);
    }

    [Fact]
    public async Task Membership_session_is_recorded_as_a_membership_payment()
    {
        var payload = Event("evt_m", "checkout.session.completed", new
        {
            id = "cs_m",
            @object = "checkout.session",
            mode = "subscription",
            payment_status = "paid",
            amount_total = 1000,
            currency = "cad",
            metadata = new { kind = "membership", memberId = Ada.ToString(), plan = "standard" },
        });

        Assert.Equal(HttpStatusCode.OK, (await Hook(payload)).StatusCode);

        var row = Assert.Single(await Payments());
        Assert.Equal(("membership", Ada, "standard", 1000L), (row.Kind, row.MemberId, row.PlanId, row.AmountCents));
    }

    [Fact]
    public async Task Subscription_events_keep_one_row_per_member()
    {
        Assert.Equal(HttpStatusCode.OK, (await Hook(Subscription("evt_s1", "customer.subscription.created", "active", Ada))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Hook(Subscription("evt_s2", "customer.subscription.updated", "past_due", Ada))).StatusCode);

        await using var db = NewDb();
        var row = await db.Subscriptions.AsNoTracking().SingleAsync(Ct);
        Assert.Equal((Ada, MembershipId.Standard, "cus_1", "sub_1", "past_due"), (row.MemberId, row.Plan, row.StripeCustomerId, row.StripeSubscriptionId, row.Status));
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_798_000_000), row.CurrentPeriodEnd);
    }

    [Fact]
    public async Task Lapsed_subscription_keeps_place()
    {
        Assert.Equal(HttpStatusCode.OK, (await Hook(Subscription("evt_l1", "customer.subscription.created", "active", Ada))).StatusCode);
        var (memberBefore, lineBefore) = await Snapshot();

        Assert.Equal(HttpStatusCode.OK, (await Hook(Subscription("evt_l2", "customer.subscription.deleted", "canceled", Ada))).StatusCode);

        var (memberAfter, lineAfter) = await Snapshot();
        Assert.Equal(MemberStatus.Available, memberAfter.Status);
        Assert.Equal(memberBefore, memberAfter);
        Assert.Equal(lineBefore, lineAfter);
        Assert.Equal((QueueState.Waiting, 3), (lineAfter.Single().State, lineAfter.Single().Position));
        await using var db = NewDb();
        Assert.Equal("canceled", (await db.Subscriptions.AsNoTracking().SingleAsync(Ct)).Status);
    }

    [Fact]
    public async Task A_late_subscription_update_does_not_revive_a_cancelled_subscription()
    {
        await Hook(Subscription("evt_o1", "customer.subscription.deleted", "canceled", Ada));
        await Hook(Subscription("evt_o2", "customer.subscription.updated", "active", Ada));

        await using var db = NewDb();
        Assert.Equal("canceled", (await db.Subscriptions.AsNoTracking().SingleAsync(Ct)).Status);
    }

    private static readonly long T0 = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds();

    [Fact]
    public async Task An_older_update_arriving_late_leaves_the_newer_status()
    {
        await Hook(Subscription("evt_n1", "customer.subscription.created", "active", Ada, created: T0));
        await Hook(Subscription("evt_n2", "customer.subscription.updated", "past_due", Ada, created: T0 + 20));
        await Hook(Subscription("evt_n3", "customer.subscription.updated", "active", Ada, created: T0 + 10));

        await using var db = NewDb();
        Assert.Equal("past_due", (await db.Subscriptions.AsNoTracking().SingleAsync(Ct)).Status);
    }

    [Fact]
    public async Task An_old_subscriptions_late_update_does_not_replace_a_newer_subscription()
    {
        await Hook(Subscription("evt_b1", "customer.subscription.created", "active", Ada, subId: "sub_A", created: T0));
        await Hook(Subscription("evt_b2", "customer.subscription.created", "active", Ada, subId: "sub_B", created: T0 + 20));
        await Hook(Subscription("evt_b3", "customer.subscription.updated", "past_due", Ada, subId: "sub_A", created: T0 + 10));

        await using var db = NewDb();
        var row = await db.Subscriptions.AsNoTracking().SingleAsync(Ct);
        Assert.Equal(("sub_B", "active"), (row.StripeSubscriptionId, row.Status));
    }

    [Fact]
    public async Task Created_and_updated_arriving_together_for_a_new_member_both_succeed_and_the_newer_wins()
    {
        var client = factory.CreateClient();
        var results = await Task.WhenAll(
            Hook(Subscription("evt_r1", "customer.subscription.created", "incomplete", Ada, created: T0), client: client),
            Hook(Subscription("evt_r2", "customer.subscription.updated", "active", Ada, created: T0 + 5), client: client));

        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        await using var db = NewDb();
        Assert.Equal("active", (await db.Subscriptions.AsNoTracking().SingleAsync(Ct)).Status);
    }

    [Fact]
    public async Task A_new_subscription_without_a_plan_in_its_metadata_takes_the_members_plan_even_when_that_is_student()
    {
        await using (var db = NewDb())
        {
            (await db.Members.SingleAsync(m => m.Id == Ada, Ct)).Plan = MembershipId.Student;
            await db.SaveChangesAsync(Ct);
        }
        await Hook(Subscription("evt_p1", "customer.subscription.created", "active", Ada, plan: null));

        await using var check = NewDb();
        Assert.Equal(MembershipId.Student, (await check.Subscriptions.AsNoTracking().SingleAsync(Ct)).Plan);

        // An update with no plan keeps what the row has, even if the member has since changed plan.
        await Hook(Subscription("evt_p2", "customer.subscription.updated", "past_due", Ada, plan: null));
        await using var after = NewDb();
        Assert.Equal(MembershipId.Student, (await after.Subscriptions.AsNoTracking().SingleAsync(Ct)).Plan);
    }

    [Fact]
    public async Task A_correctly_signed_body_that_is_not_an_event_is_400()
    {
        foreach (var payload in new[] { "not json at all", "{\"id\":", "[]", "" })
        {
            var res = await Hook(payload);
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
            Assert.False((await Body(res)).GetProperty("ok").GetBoolean());
        }
    }

    [Fact]
    public async Task Events_we_do_not_use_are_acknowledged_and_remembered()
    {
        var res = await Hook(Event("evt_other", "charge.refunded", new { id = "ch_1", @object = "charge" }));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        await using var db = NewDb();
        Assert.Single(await db.StripeEvents.ToListAsync(Ct));
        Assert.Empty(await Payments());
    }

    /// <summary>Ada's status and plan, and every line entry (opening, member, state, tier, position), as plain values that compare by content.</summary>
    private async Task<((MemberStatus Status, MembershipId Plan, DateOnly AvailableFrom), List<(Guid Opening, Guid Member, QueueState State, int Tier, int Position)> Lines)> Snapshot()
    {
        await using var db = NewDb();
        var m = await db.Members.AsNoTracking().SingleAsync(x => x.Id == Ada, Ct);
        var lines = (await db.QueueEntries.AsNoTracking().OrderBy(q => q.OpeningId).ThenBy(q => q.MemberId).ToListAsync(Ct))
            .Select(q => (q.OpeningId, q.MemberId, q.State, q.Tier, q.Position)).ToList();
        return ((m.Status, m.Plan, m.AvailableFrom), lines);
    }

    // ---- checkout ----

    [Fact]
    public async Task Advert_checkout_opens_a_session_at_the_plan_price()
    {
        var res = await factory.CreateClient().PostAsJsonAsync("/v1/checkout/advert", new { planId = "featured" }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await Body(res);
        Assert.True(body.GetProperty("ok").GetBoolean());
        Assert.StartsWith("https://checkout.stripe.test/", body.GetProperty("url").GetString());
        var req = Assert.Single(factory.Stripe.Requests);
        Assert.Equal((24900L, false, "txcd_10000000", "Job Rotator: Featured listing"), (req.AmountCents, req.Monthly, req.TaxCode, req.Name));
        Assert.Equal("Top placement and a spot on the home page.", req.Description);
        Assert.Equal($"{ApiFactory.AllowedOrigin}/?checkout=success&session_id={{CHECKOUT_SESSION_ID}}", req.SuccessUrl);
        Assert.Equal($"{ApiFactory.AllowedOrigin}/?checkout=cancelled", req.CancelUrl);
        Assert.Equal(new Dictionary<string, string> { ["kind"] = "advert", ["planId"] = "featured" }, req.Metadata);
        Assert.Equal(["card"], req.PaymentMethodTypes);

        await factory.CreateClient().PostAsJsonAsync("/v1/checkout/advert", new { planId = "standard" }, Ct);
        Assert.Equal(9900, factory.Stripe.Requests[1].AmountCents);
    }

    [Fact]
    public async Task Advert_checkout_rejects_an_unknown_plan()
    {
        foreach (var plan in new object?[] { "gold", null, "" })
        {
            var res = await factory.CreateClient().PostAsJsonAsync("/v1/checkout/advert", new { planId = plan }, Ct);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
            Assert.Equal("Choose a package.", (await Body(res)).GetProperty("errors").GetProperty("planId").GetString());
        }
        Assert.Empty(factory.Stripe.Requests);
    }

    [Fact]
    public async Task Advert_checkout_for_an_opening_needs_its_employer()
    {
        var anon = await factory.CreateClient().PostAsJsonAsync("/v1/checkout/advert", new { planId = "featured", openingId = AcmeOpening }, Ct);
        var member = await As("user_ada").PostAsJsonAsync("/v1/checkout/advert", new { planId = "featured", openingId = AcmeOpening }, Ct);
        var rival = await As("user_rival").PostAsJsonAsync("/v1/checkout/advert", new { planId = "featured", openingId = AcmeOpening }, Ct);
        var missing = await As("user_acme").PostAsJsonAsync("/v1/checkout/advert", new { planId = "featured", openingId = Guid.NewGuid() }, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, member.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, rival.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Empty(factory.Stripe.Requests);

        var ok = await As("user_acme").PostAsJsonAsync("/v1/checkout/advert", new { planId = "featured", openingId = AcmeOpening }, Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var meta = factory.Stripe.Requests.Single().Metadata;
        Assert.Equal((AcmeOpening.ToString(), Acme.ToString()), (meta["openingId"], meta["employerId"]));
    }

    [Fact]
    public async Task Advert_checkout_says_so_when_stripe_is_down()
    {
        factory.Stripe.Down = true;

        var res = await factory.CreateClient().PostAsJsonAsync("/v1/checkout/advert", new { planId = "standard" }, Ct);

        Assert.Equal(HttpStatusCode.BadGateway, res.StatusCode);
        Assert.False((await Body(res)).GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task Member_checkout_opens_a_monthly_subscription_at_the_plan_price()
    {
        var res = await As("user_ada").PostAsync("/v1/me/subscription/checkout", null, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.StartsWith("https://checkout.stripe.test/", (await Body(res)).GetProperty("url").GetString());
        var req = Assert.Single(factory.Stripe.Requests);
        Assert.Equal((1000L, true), (req.AmountCents, req.Monthly));
        Assert.Equal(new Dictionary<string, string> { ["kind"] = "membership", ["memberId"] = Ada.ToString(), ["plan"] = "standard" }, req.Metadata);
        Assert.Equal("ada@example.test", req.CustomerEmail);
        Assert.Equal(["card"], req.PaymentMethodTypes);
    }

    [Theory]
    [InlineData(MembershipId.Student, 500)]
    [InlineData(MembershipId.Senior, 500)]
    public async Task Member_checkout_prices_follow_the_plan(MembershipId plan, long cents)
    {
        await using (var db = NewDb())
        {
            (await db.Members.SingleAsync(m => m.Id == Ada, Ct)).Plan = plan;
            await db.SaveChangesAsync(Ct);
        }

        await As("user_ada").PostAsync("/v1/me/subscription/checkout", null, Ct);

        Assert.Equal(cents, factory.Stripe.Requests.Single().AmountCents);
    }

    [Fact]
    public async Task Volunteer_checkout_is_422()
    {
        var res = await As("user_vera").PostAsync("/v1/me/subscription/checkout", null, Ct);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Equal("The volunteer plan is free.", (await Body(res)).GetProperty("message").GetString());
        Assert.Empty(factory.Stripe.Requests);
    }

    [Fact]
    public async Task Member_checkout_is_for_members()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PostAsync("/v1/me/subscription/checkout", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_acme").PostAsync("/v1/me/subscription/checkout", null, Ct)).StatusCode);
    }

    // ---- the buyer comes back: recorded from Stripe's own answer, with or without a webhook ----

    private static CheckoutStatus Paid(string id, long cents, Dictionary<string, string> metadata, Stripe.Subscription? sub = null, bool paid = true) =>
        new(paid, cents, "CAD", new Stripe.Checkout.Session
        {
            Id = id, PaymentStatus = paid ? "paid" : "unpaid", AmountTotal = cents, Currency = "cad", Metadata = metadata, Subscription = sub,
            CustomerDetails = new Stripe.Checkout.SessionCustomerDetails { Email = "buyer@example.test", Name = "Bo Buyer" },
        });

    private static Dictionary<string, string> AdaPays(string plan = "standard") => new() { ["kind"] = "membership", ["memberId"] = Ada.ToString(), ["plan"] = plan };

    private static Stripe.Subscription ActiveSub(string id = "sub_1", string plan = "standard") =>
        new() { Id = id, Status = "active", CustomerId = "cus_1", Metadata = AdaPays(plan) };

    private Task<HttpResponseMessage> ComeBack(string session) => factory.CreateClient().GetAsync($"/v1/checkout/sessions/{session}", Ct);

    private async Task<JsonElement> MyMembership() => await Body(await As("user_ada").GetAsync("/v1/me/subscription", Ct));

    [Fact]
    public async Task A_member_who_comes_back_from_paying_has_a_membership_and_a_receipt_without_any_webhook()
    {
        Assert.Equal(JsonValueKind.Null, (await MyMembership()).GetProperty("subscription").ValueKind);
        factory.Stripe.Sessions["cs_ada"] = Paid("cs_ada", 1000, AdaPays(), ActiveSub());

        var back = await Body(await ComeBack("cs_ada"));

        Assert.Equal(("membership", true, true), (back.GetProperty("kind").GetString(), back.GetProperty("paid").GetBoolean(), back.GetProperty("testMode").GetBoolean()));
        var mine = await MyMembership();
        var sub = mine.GetProperty("subscription");
        Assert.Equal(("active", true, 1000L, false), (sub.GetProperty("status").GetString(), sub.GetProperty("live").GetBoolean(), sub.GetProperty("monthlyCents").GetInt64(), sub.GetProperty("cancelAtPeriodEnd").GetBoolean()));
        Assert.Equal(1000, Assert.Single(mine.GetProperty("receipts").EnumerateArray()).GetProperty("amountCents").GetInt64());
    }

    [Fact]
    public async Task Coming_back_and_the_webhook_together_record_one_payment_and_one_featured_month()
    {
        var meta = new Dictionary<string, string> { ["kind"] = "advert", ["planId"] = "featured", ["openingId"] = AcmeOpening.ToString(), ["employerId"] = Acme.ToString() };
        factory.Stripe.Sessions["cs_both"] = Paid("cs_both", 24900, meta);
        var payload = Session("evt_both", "cs_both", "featured", 24900, AcmeOpening.ToString(), Acme);

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => i % 2 == 0 ? ComeBack("cs_both") : Hook(payload)));

        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Single(await Payments());
        await using var db = NewDb();
        var until = (await db.Openings.AsNoTracking().SingleAsync(o => o.Id == AcmeOpening, Ct)).FeaturedUntil;
        Assert.InRange(until!.Value, DateTimeOffset.UtcNow.AddDays(29), DateTimeOffset.UtcNow.AddDays(31));
    }

    [Fact]
    public async Task Coming_back_unpaid_or_with_a_session_from_elsewhere_records_nothing()
    {
        factory.Stripe.Sessions["cs_unpaid"] = Paid("cs_unpaid", 1000, AdaPays(), paid: false);
        factory.Stripe.Sessions["cs_other"] = Paid("cs_other", 1000, []);

        Assert.False((await Body(await ComeBack("cs_unpaid"))).GetProperty("paid").GetBoolean());
        await ComeBack("cs_other");

        Assert.Empty(await Payments());
    }

    [Fact]
    public async Task A_paid_advert_with_no_opening_tells_the_team_and_the_buyer()
    {
        var mail = factory.Services.GetRequiredService<MemoryMailer>();
        mail.Clear();
        factory.Stripe.Sessions["cs_ad"] = Paid("cs_ad", 9900, new() { ["kind"] = "advert", ["planId"] = "standard" });

        await ComeBack("cs_ad");
        await ComeBack("cs_ad");

        var buyer = Assert.Single(mail.Sent, m => m.To.Contains("buyer@example.test"));
        Assert.Contains("$99", buyer.Text);
        Assert.Contains("Hi Bo,", buyer.Text);
        var team = Assert.Single(mail.Sent, m => m.Subject == "Advert paid: Standard listing");
        Assert.Equal("buyer@example.test", team.ReplyTo);
        Assert.Equal(2, mail.Sent.Count);
    }

    // ---- a membership after it is paid ----

    private async Task AdaHasPaid(string plan = "standard")
    {
        factory.Stripe.SubscriptionMember = Ada;
        factory.Stripe.Sessions["cs_start"] = Paid("cs_start", 1000, AdaPays(plan), ActiveSub(plan: plan));
        await ComeBack("cs_start");
    }

    [Fact]
    public async Task A_paying_member_cannot_be_charged_for_a_second_membership()
    {
        await AdaHasPaid();

        var res = await As("user_ada").PostAsync("/v1/me/subscription/checkout", null, Ct);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Empty(factory.Stripe.Requests);
    }

    [Fact]
    public async Task Paying_twice_from_two_tabs_ends_the_first_subscription()
    {
        await AdaHasPaid();
        factory.Stripe.Sessions["cs_again"] = Paid("cs_again", 1000, AdaPays(), ActiveSub("sub_2"));

        await ComeBack("cs_again");

        Assert.Equal(["sub_1"], factory.Stripe.CancelledSubscriptions);
        await using var db = NewDb();
        Assert.Equal("sub_2", (await db.Subscriptions.AsNoTracking().SingleAsync(Ct)).StripeSubscriptionId);
    }

    [Fact]
    public async Task A_member_can_stop_renewing_and_change_their_mind()
    {
        await AdaHasPaid();

        var stopped = await Body(await As("user_ada").PatchAsJsonAsync("/v1/me/subscription", new { renew = false }, Ct));
        Assert.Equal((true, true), (stopped.GetProperty("subscription").GetProperty("cancelAtPeriodEnd").GetBoolean(), stopped.GetProperty("subscription").GetProperty("live").GetBoolean()));
        var again = await Body(await As("user_ada").PatchAsJsonAsync("/v1/me/subscription", new { renew = true }, Ct));
        Assert.False(again.GetProperty("subscription").GetProperty("cancelAtPeriodEnd").GetBoolean());
        // Asking for what it already is does not bother Stripe.
        await As("user_ada").PatchAsJsonAsync("/v1/me/subscription", new { renew = true }, Ct);

        Assert.Equal(["sub_1 cancel", "sub_1 renew"], factory.Stripe.Changes);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await As("user_ada").PatchAsJsonAsync("/v1/me/subscription", new { }, Ct)).StatusCode);
    }

    [Fact]
    public async Task Renewal_needs_a_paid_membership()
    {
        Assert.Equal(HttpStatusCode.Conflict, (await As("user_ada").PatchAsJsonAsync("/v1/me/subscription", new { renew = false }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_acme").PatchAsJsonAsync("/v1/me/subscription", new { renew = false }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_acme").GetAsync("/v1/me/subscription", Ct)).StatusCode);
    }

    [Fact]
    public async Task Changing_plan_changes_what_a_paying_member_is_charged()
    {
        await AdaHasPaid();

        Assert.Equal(HttpStatusCode.OK, (await As("user_ada").PatchAsJsonAsync("/v1/me/member", new { plan = "student" }, Ct)).StatusCode);
        Assert.Equal(500, (await MyMembership()).GetProperty("subscription").GetProperty("monthlyCents").GetInt64());
        Assert.Equal(HttpStatusCode.OK, (await As("user_ada").PatchAsJsonAsync("/v1/me/member", new { plan = "volunteer" }, Ct)).StatusCode);

        Assert.Equal(["sub_1 Student", "sub_1 cancel"], factory.Stripe.Changes);
    }

    [Fact]
    public async Task A_plan_change_stripe_refuses_changes_nothing()
    {
        await AdaHasPaid();
        factory.Stripe.Down = true;

        var res = await As("user_ada").PatchAsJsonAsync("/v1/me/member", new { plan = "student", headline = "New" }, Ct);

        Assert.Equal(HttpStatusCode.BadGateway, res.StatusCode);
        await using var db = NewDb();
        var ada = await db.Members.AsNoTracking().SingleAsync(m => m.Id == Ada, Ct);
        Assert.Equal((MembershipId.Standard, ""), (ada.Plan, ada.Headline));
    }

    [Fact]
    public async Task Someone_who_has_not_paid_changes_plan_without_stripe()
    {
        factory.Stripe.Down = true;

        Assert.Equal(HttpStatusCode.OK, (await As("user_ada").PatchAsJsonAsync("/v1/me/member", new { plan = "student" }, Ct)).StatusCode);
        Assert.Empty(factory.Stripe.Changes);
    }

    [Fact]
    public async Task A_renewal_invoice_is_a_new_receipt_and_the_first_invoice_is_not()
    {
        string Invoice(string evt, string id, string reason) => Event(evt, "invoice.paid", new
        {
            id, @object = "invoice", billing_reason = reason, amount_paid = 1000, currency = "cad",
            parent = new { type = "subscription_details", subscription_details = new { subscription = "sub_1", metadata = AdaPays() } },
        });

        await Hook(Invoice("evt_i0", "in_0", "subscription_create"));
        await Hook(Invoice("evt_i1", "in_1", "subscription_cycle"));
        await Hook(Invoice("evt_i1b", "in_1", "subscription_cycle"));

        var row = Assert.Single(await Payments());
        Assert.Equal(("membership", "in_1", Ada, 1000L), (row.Kind, row.StripeSessionId, row.MemberId, row.AmountCents));
    }

    // ---- buyouts ----

    private static readonly Guid Deal = Fixtures.Id(300);

    private async Task AddBuyout(BuyoutStatus status)
    {
        await using var db = NewDb();
        db.Buyouts.Add(new BuyoutEntity { Id = Deal, MemberId = Ada, EmployerId = Acme, Role = "Line cook", AmountCents = 150_000, Status = status, CreatedAt = Fixtures.Now });
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task A_company_pays_the_buyout_it_promised()
    {
        await AddBuyout(BuyoutStatus.Accepted);

        Assert.Equal(HttpStatusCode.OK, (await As("user_acme").PostAsync($"/v1/me/buyouts/{Deal}/checkout", null, Ct)).StatusCode);
        var req = Assert.Single(factory.Stripe.Requests);
        Assert.Equal((150_000L, false, "Job Rotator: contract buyout for Ada"), (req.AmountCents, req.Monthly, req.Name));
        Assert.StartsWith($"{ApiFactory.AllowedOrigin}/hire?tab=payments&checkout=success", req.SuccessUrl);

        factory.Stripe.Sessions["cs_deal"] = Paid("cs_deal", 150_000, new(req.Metadata));
        await ComeBack("cs_deal");

        var buyout = Assert.Single((await Body(await As("user_acme").GetAsync("/v1/me/buyouts", Ct))).GetProperty("buyouts").EnumerateArray());
        Assert.Equal(JsonValueKind.String, buyout.GetProperty("fundedAt").ValueKind);
        Assert.Equal("accepted", buyout.GetProperty("status").GetString());
        Assert.Equal(("buyout", 150_000L), ((await Payments()).Single().Kind, (await Payments()).Single().AmountCents));
        Assert.Equal(HttpStatusCode.Conflict, (await As("user_acme").PostAsync($"/v1/me/buyouts/{Deal}/checkout", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await As("user_root").PostAsync($"/v1/admin/buyouts/{Deal}/paid", null, Ct)).StatusCode);
    }

    [Theory]
    [InlineData(BuyoutStatus.Offered)]
    [InlineData(BuyoutStatus.Declined)]
    [InlineData(BuyoutStatus.Paid)]
    public async Task Only_an_accepted_buyout_can_be_paid(BuyoutStatus status)
    {
        await AddBuyout(status);

        Assert.Equal(HttpStatusCode.Conflict, (await As("user_acme").PostAsync($"/v1/me/buyouts/{Deal}/checkout", null, Ct)).StatusCode);
        Assert.Empty(factory.Stripe.Requests);
    }

    [Fact]
    public async Task A_buyout_is_paid_only_by_its_own_company()
    {
        await AddBuyout(BuyoutStatus.Accepted);
        Assert.Equal(HttpStatusCode.NotFound, (await As("user_rival").PostAsync($"/v1/me/buyouts/{Deal}/checkout", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_ada").PostAsync($"/v1/me/buyouts/{Deal}/checkout", null, Ct)).StatusCode);

        factory.Stripe.Sessions["cs_wrong"] = Paid("cs_wrong", 150_000, new() { ["kind"] = "buyout", ["buyoutId"] = Deal.ToString(), ["employerId"] = Rival.ToString() });
        await ComeBack("cs_wrong");

        await using var db = NewDb();
        Assert.Null((await db.Buyouts.AsNoTracking().SingleAsync(Ct)).FundedAt);
    }

    [Fact]
    public async Task A_failed_month_is_emailed_once_and_the_card_can_be_changed()
    {
        Assert.Equal(HttpStatusCode.Conflict, (await As("user_ada").PostAsync("/v1/me/subscription/card", null, Ct)).StatusCode);
        factory.Stripe.Sessions["cs_ada"] = Paid("cs_ada", 1000, AdaPays(), ActiveSub());
        await ComeBack("cs_ada");
        factory.Mailer.Clear();

        var soon = DateTimeOffset.UtcNow.AddMinutes(1).ToUnixTimeSeconds();
        await Hook(Subscription("evt_late", "customer.subscription.updated", "past_due", Ada, created: soon));
        await Hook(Subscription("evt_later", "customer.subscription.updated", "past_due", Ada, created: soon + 60));

        Assert.Equal("Your membership payment did not go through", Assert.Single(factory.Mailer.Sent).Subject);
        var url = (await Body(await As("user_ada").PostAsync("/v1/me/subscription/card", null, Ct))).GetProperty("url").GetString();
        Assert.StartsWith("https://stripe.test/card/cus_1?return=", url);
        Assert.EndsWith("/account?tab=membership", url);
    }

    // ---- paying a buyout into the member's own account ----

    private async Task FundAsync()
    {
        await AddBuyout(BuyoutStatus.Accepted);
        factory.Stripe.Sessions["cs_test_deal"] = Paid("cs_test_deal", 150_000,
            new() { ["kind"] = "buyout", ["buyoutId"] = Deal.ToString(), ["employerId"] = Acme.ToString(), ["memberId"] = Ada.ToString() });
        await ComeBack("cs_test_deal");
    }

    private Task<HttpResponseMessage> PayOut(string clerkId = "user_ada") => As(clerkId).PostAsync($"/v1/me/buyouts/{Deal}/payout", null, Ct);

    private async Task<string> OpenAccount() =>
        (await Body(await As("user_ada").PostAsync("/v1/me/payouts/account", null, Ct))).GetProperty("url").GetString()!;

    [Fact]
    public async Task A_member_connects_a_bank_account_and_sends_their_buyout_there_once()
    {
        async Task<JsonElement> Mine() => (await Body(await As("user_ada").GetAsync("/v1/me/payouts", Ct))).GetProperty("account");
        await AddBuyout(BuyoutStatus.Accepted);
        Assert.Equal(JsonValueKind.Null, (await Mine()).ValueKind);

        // Not until the company has paid.
        Assert.Equal(HttpStatusCode.Conflict, (await PayOut()).StatusCode);
        factory.Mailer.Clear();
        factory.Stripe.Sessions["cs_test_deal"] = Paid("cs_test_deal", 150_000,
            new() { ["kind"] = "buyout", ["buyoutId"] = Deal.ToString(), ["employerId"] = Acme.ToString(), ["memberId"] = Ada.ToString() });
        await ComeBack("cs_test_deal");
        Assert.Contains("ada@example.test", Assert.Single(factory.Mailer.Sent, m => m.Subject == "Your $1,500 is ready").To);

        // Nor until their account is ready. Asking twice carries on with the same one.
        Assert.Equal(HttpStatusCode.Conflict, (await PayOut()).StatusCode);
        var setup = await OpenAccount();
        Assert.StartsWith("https://stripe.test/setup/", setup);
        Assert.EndsWith("/account?payouts=done", setup);
        Assert.Equal(setup, await OpenAccount());
        Assert.False((await Mine()).GetProperty("ready").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await PayOut()).StatusCode);

        var account = Assert.Single(factory.Stripe.PayoutAccounts.Keys);
        factory.Stripe.PayoutAccounts[account] = new PayoutAccount(true, true, "TEST BANK", "6789");
        Assert.Equal("6789", (await Mine()).GetProperty("last4").GetString());
        Assert.StartsWith("https://stripe.test/dashboard/", await OpenAccount());

        // Two clicks at once: it is sent once, and the company and staff see it as paid.
        var both = await Task.WhenAll(PayOut(), PayOut());
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], both.Select(r => r.StatusCode).Order());
        Assert.Equal($"{Deal} cs_test_deal {account}", Assert.Single(factory.Stripe.Transfers));
        var buyout = Assert.Single((await Body(await As("user_acme").GetAsync("/v1/me/buyouts", Ct))).GetProperty("buyouts").EnumerateArray());
        Assert.Equal(("paid", true), (buyout.GetProperty("status").GetString(), buyout.GetProperty("paidToAccount").GetBoolean()));
        Assert.Equal(HttpStatusCode.Conflict, (await As("user_root").PostAsync($"/v1/admin/buyouts/{Deal}/paid", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task A_buyout_goes_only_to_its_own_member_and_stays_owed_when_stripe_is_down()
    {
        await FundAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await PayOut("user_vera")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PayOut("user_acme")).StatusCode);
        await OpenAccount();
        factory.Stripe.PayoutAccounts[factory.Stripe.PayoutAccounts.Keys.Single()] = new PayoutAccount(true, true, null, null);

        factory.Stripe.Down = true;
        Assert.Equal(HttpStatusCode.BadGateway, (await PayOut()).StatusCode);
        factory.Stripe.Down = false;
        Assert.Equal(HttpStatusCode.OK, (await PayOut()).StatusCode);
    }

    [Fact]
    public async Task An_account_stripe_no_longer_knows_is_replaced()
    {
        await OpenAccount();
        factory.Stripe.PayoutAccounts.Clear();

        Assert.Contains("_2", await OpenAccount());
    }

    [Fact]
    public async Task Without_stripe_connect_the_site_is_told_and_nothing_can_be_sent()
    {
        await FundAsync();
        factory.Stripe.PayoutsEnabled = false;

        Assert.False((await Body(await As("user_ada").GetAsync("/v1/me/payouts", Ct))).GetProperty("enabled").GetBoolean());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await As("user_ada").PostAsync("/v1/me/payouts/account", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await PayOut()).StatusCode);
    }

    // ---- receipts ----

    [Fact]
    public async Task Whoever_paid_gets_a_pdf_receipt_and_nobody_else_does()
    {
        await FundAsync();
        factory.Stripe.Sessions["cs_test_month"] = Paid("cs_test_month", 1000, new() { ["kind"] = "membership", ["memberId"] = Ada.ToString(), ["plan"] = "standard" });
        await ComeBack("cs_test_month");
        async Task<List<JsonElement>> Receipts(string who) => [.. (await Body(await As(who).GetAsync("/v1/me/receipts", Ct))).GetProperty("receipts").EnumerateArray()];

        // The company sees what it paid; the member sees their membership, not the company's buyout.
        var (company, member) = (Assert.Single(await Receipts("user_acme")), Assert.Single(await Receipts("user_ada")));
        Assert.Equal(("buyout", "Ada"), (company.GetProperty("kind").GetString(), company.GetProperty("forName").GetString()));
        Assert.Equal("membership", member.GetProperty("kind").GetString());

        var id = company.GetProperty("id").GetGuid();
        var pdf = await As("user_acme").GetAsync($"/v1/me/receipts/{id}", Ct);
        Assert.True(pdf.IsSuccessStatusCode, await pdf.Content.ReadAsStringAsync(Ct));
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        using (var doc = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(await pdf.Content.ReadAsByteArrayAsync(Ct)), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import))
        {
            Assert.Equal(1, doc.PageCount);
            Assert.Matches("^Receipt JR-[0-9]{8}-[0-9A-F]{6}$", doc.Info.Title);
        }

        foreach (var (who, status) in new[] { ("user_ada", HttpStatusCode.NotFound), ("user_rival", HttpStatusCode.NotFound), ("user_root", HttpStatusCode.Forbidden) })
            Assert.Equal(status, (await As(who).GetAsync($"/v1/me/receipts/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync($"/v1/me/receipts/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await As("user_root").GetAsync($"/v1/admin/payments/{id}/receipt", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_acme").GetAsync($"/v1/admin/payments/{id}/receipt", Ct)).StatusCode);

        // Someone just back from paying holds the session's id and may not be signed in.
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync("/v1/checkout/sessions/cs_test_month/receipt", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().GetAsync("/v1/checkout/sessions/cs_test_other/receipt", Ct)).StatusCode);
    }

    // ---- what the site is told ----

    [Fact]
    public async Task The_site_is_told_whether_it_can_take_payments()
    {
        var on = await Body(await factory.CreateClient().GetAsync("/v1/checkout/config", Ct));
        Assert.Equal((true, true), (on.GetProperty("enabled").GetBoolean(), on.GetProperty("testMode").GetBoolean()));
        using var off = PaymentsOff();
        Assert.False((await Body(await off.CreateClient().GetAsync("/v1/checkout/config", Ct))).GetProperty("enabled").GetBoolean());
    }

    // ---- admin ----

    [Fact]
    public async Task Admin_sees_who_paid_the_total_and_what_memberships_bring_in()
    {
        await AdaHasPaid();
        await Hook(Session("evt_w", "cs_w", "standard", 9900, employerId: Acme));

        var body = await Body(await As("user_root").GetAsync("/v1/admin/payments", Ct));

        Assert.Equal((10_900L, 1, 1000L), (body.GetProperty("totalCents").GetInt64(), body.GetProperty("payingMembers").GetInt32(), body.GetProperty("monthlyCents").GetInt64()));
        Assert.Equal(["Acme Kitchen", "Ada Member"], body.GetProperty("payments").EnumerateArray().Select(p => p.GetProperty("who").GetString()).Order());
    }

    [Fact]
    public async Task Admin_lists_payments_newest_first_and_others_cannot()
    {
        await Hook(Session("evt_a1", "cs_a1", "standard", 9900, employerId: Acme));
        await Task.Delay(20, Ct);
        await Hook(Session("evt_a2", "cs_a2", "featured", 24900, AcmeOpening.ToString(), Acme));

        var res = await As("user_root").GetAsync("/v1/admin/payments", Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var rows = (await Body(res)).GetProperty("payments").EnumerateArray().ToList();
        Assert.Equal(new[] { "cs_a2", "cs_a1" }, rows.Select(r => r.GetProperty("stripeSessionId").GetString()));
        Assert.Equal(24900, rows[0].GetProperty("amountCents").GetInt64());
        Assert.Equal("advert", rows[0].GetProperty("kind").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_acme").GetAsync("/v1/admin/payments", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/v1/admin/payments", Ct)).StatusCode);
    }

    // ---- checkout status ----

    [Fact]
    public async Task Checkout_status_reports_a_paid_session_in_cents()
    {
        factory.Stripe.Sessions["cs_paid"] = new CheckoutStatus(Paid: true, AmountCents: 24900, Currency: "CAD");

        var res = await factory.CreateClient().GetAsync("/v1/checkout/sessions/cs_paid", Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await Body(res);
        Assert.True(body.GetProperty("paid").GetBoolean());
        Assert.Equal(24900, body.GetProperty("amountCents").GetInt64());
        Assert.Equal("CAD", body.GetProperty("currency").GetString());
    }

    [Fact]
    public async Task Checkout_status_of_an_unknown_session_is_404()
    {
        var res = await factory.CreateClient().GetAsync("/v1/checkout/sessions/cs_nobody", Ct);

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal("We could not find that payment.", (await Body(res)).GetProperty("message").GetString());
    }

    [Fact]
    public async Task Checkout_status_needs_a_session_id()
    {
        var res = await factory.CreateClient().GetAsync("/v1/checkout/sessions/pi_not_a_session", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.False((await Body(res)).GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task Checkout_status_answers_503_when_payments_are_not_set_up()
    {
        using var off = PaymentsOff();

        var res = await off.CreateClient().GetAsync("/v1/checkout/sessions/cs_paid", Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, res.StatusCode);
    }
}
