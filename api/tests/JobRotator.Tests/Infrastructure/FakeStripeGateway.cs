using System.Collections.Concurrent;
using JobRotator.Api.Services;

namespace JobRotator.Tests.Infrastructure;

/// <summary>Records the Checkout sessions the API asked for, and never calls Stripe.</summary>
public sealed class FakeStripeGateway : IStripeGateway
{
    private readonly ConcurrentQueue<CheckoutRequest> _requests = new();

    public IReadOnlyList<CheckoutRequest> Requests => _requests.ToArray();

    /// <summary>When set, creating a session throws, as if Stripe were down.</summary>
    public bool Down { get; set; }

    public void Clear()
    {
        _requests.Clear();
        Down = false;
    }

    public Task<string> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct)
    {
        if (Down) throw new HttpRequestException("Stripe is down.");
        _requests.Enqueue(request);
        return Task.FromResult($"https://checkout.stripe.test/c/pay_{_requests.Count}");
    }
}
