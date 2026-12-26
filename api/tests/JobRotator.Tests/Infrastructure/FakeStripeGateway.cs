using System.Collections.Concurrent;
using JobRotator.Api.Domain;
using JobRotator.Api.Services;
using Stripe;

namespace JobRotator.Tests.Infrastructure;

/// <summary>Records the Checkout sessions the API asked for, and never calls Stripe.</summary>
public sealed class FakeStripeGateway : IStripeGateway
{
    private readonly ConcurrentQueue<CheckoutRequest> _requests = new();

    private readonly ConcurrentQueue<string> _cancelled = new();

    public IReadOnlyList<CheckoutRequest> Requests => _requests.ToArray();

    /// <summary>The subscription ids the API asked to cancel.</summary>
    public IReadOnlyList<string> CancelledSubscriptions => _cancelled.ToArray();

    public Task CancelSubscriptionAsync(string subscriptionId, CancellationToken ct)
    {
        if (Down) throw new HttpRequestException("Stripe is down.");
        // Stripe refuses to cancel twice with a 400, and the real gateway turns that into success; the fake makes a second call visible.
        if (_cancelled.Contains(subscriptionId)) throw new InvalidOperationException("already canceled");
        _cancelled.Enqueue(subscriptionId);
        return Task.CompletedTask;
    }

    /// <summary>When set, creating a session throws, as if Stripe were down.</summary>
    public bool Down { get; set; }

    /// <summary>The Checkout sessions Stripe knows, by id. Any other id is unknown.</summary>
    public ConcurrentDictionary<string, CheckoutStatus> Sessions { get; } = new();

    public bool Enabled => true;

    public bool TestMode => true;

    /// <summary>The changes the API asked for, as "sub_1 cancel", "sub_1 renew" or "sub_1 Student".</summary>
    public ConcurrentQueue<string> Changes { get; } = new();

    public Task<Subscription> SetCancelAtPeriodEndAsync(string subscriptionId, bool cancel, CancellationToken ct) =>
        Change(subscriptionId, cancel ? "cancel" : "renew", cancel, null);

    public Task<Subscription> ChangePlanAsync(string subscriptionId, MembershipId plan, CancellationToken ct) =>
        Change(subscriptionId, plan.ToString(), false, plan);

    /// <summary>Whose subscription the fake returns: Stripe keeps the member on the subscription's own metadata.</summary>
    public Guid SubscriptionMember { get; set; }

    private Task<Subscription> Change(string id, string what, bool cancel, MembershipId? plan)
    {
        if (Down) throw new HttpRequestException("Stripe is down.");
        Changes.Enqueue($"{id} {what}");
        var metadata = new Dictionary<string, string> { ["kind"] = "membership", ["memberId"] = SubscriptionMember.ToString() };
        if (plan is not null) metadata["plan"] = plan.Value.ToString().ToLowerInvariant();
        return Task.FromResult(new Subscription { Id = id, Status = "active", CustomerId = "cus_1", CancelAtPeriodEnd = cancel, Metadata = metadata });
    }

    public Task<CheckoutStatus?> GetCheckoutAsync(string sessionId, CancellationToken ct) =>
        Task.FromResult(Sessions.TryGetValue(sessionId, out var status) ? status : null);

    public Task<string> CardPageAsync(string customerId, string subscriptionId, string returnUrl, CancellationToken ct) =>
        Down ? throw new HttpRequestException("Stripe is down.") : Task.FromResult($"https://stripe.test/card/{customerId}?return={returnUrl}");

    public bool PayoutsEnabled { get; set; } = true;

    /// <summary>The members' accounts, by id. Tests set how far each one has got.</summary>
    public ConcurrentDictionary<string, PayoutAccount> PayoutAccounts { get; } = new();

    /// <summary>What was sent, as "buyout session account".</summary>
    public ConcurrentQueue<string> Transfers { get; } = new();

    public Task<string> CreatePayoutAccountAsync(Guid memberId, string email, string? replaces, CancellationToken ct)
    {
        if (Down) throw new HttpRequestException("Stripe is down.");
        var id = $"acct_{memberId:N}{(replaces is null ? "" : "_2")}";
        PayoutAccounts.TryAdd(id, new PayoutAccount(false, false, null, null));
        return Task.FromResult(id);
    }

    public Task<PayoutAccount?> GetPayoutAccountAsync(string accountId, CancellationToken ct) =>
        Down ? throw new HttpRequestException("Stripe is down.") : Task.FromResult(PayoutAccounts.GetValueOrDefault(accountId));

    public Task<string> PayoutSetupAsync(string accountId, string doneUrl, string againUrl, CancellationToken ct) => Task.FromResult($"https://stripe.test/setup/{accountId}?return={doneUrl}");

    public Task<string> PayoutDashboardAsync(string accountId, CancellationToken ct) => Task.FromResult($"https://stripe.test/dashboard/{accountId}");

    public Task<string> SendBuyoutAsync(Guid buyoutId, string sessionId, string accountId, CancellationToken ct)
    {
        if (Down) throw new HttpRequestException("Stripe is down.");
        Transfers.Enqueue($"{buyoutId} {sessionId} {accountId}");
        return Task.FromResult("tr_1");
    }

    public void Clear()
    {
        PayoutsEnabled = true;
        PayoutAccounts.Clear();
        Transfers.Clear();
        _requests.Clear();
        Sessions.Clear();
        _cancelled.Clear();
        Changes.Clear();
        Down = false;
    }

    public Task<string> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct)
    {
        if (Down) throw new HttpRequestException("Stripe is down.");
        _requests.Enqueue(request);
        return Task.FromResult($"https://checkout.stripe.test/c/pay_{_requests.Count}");
    }
}
