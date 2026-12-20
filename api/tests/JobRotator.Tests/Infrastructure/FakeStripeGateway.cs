using System.Collections.Concurrent;
using JobRotator.Api.Services;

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

    public Task<CheckoutStatus?> GetCheckoutAsync(string sessionId, CancellationToken ct) =>
        Task.FromResult(Sessions.TryGetValue(sessionId, out var status) ? status : null);

    public void Clear()
    {
        _requests.Clear();
        Sessions.Clear();
        _cancelled.Clear();
        Down = false;
    }

    public Task<string> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct)
    {
        if (Down) throw new HttpRequestException("Stripe is down.");
        _requests.Enqueue(request);
        return Task.FromResult($"https://checkout.stripe.test/c/pay_{_requests.Count}");
    }
}
