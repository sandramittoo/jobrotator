using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobRotator.Api.Domain;
using JobRotator.Api.Services;
using Xunit;

namespace JobRotator.Tests.Infrastructure;

/// <summary>Finishing joining in tests: Clerk vouching for an email and phone, and signing the agreement.</summary>
public static class TestJoining
{
    private static int _phones;

    /// <summary>A phone number no other test member uses, typed the way people type it.</summary>
    public static string NextPhone()
    {
        var n = Interlocked.Increment(ref _phones);
        return $"647-{n / 10000 % 1000:D3}-{n % 10000:D4}";
    }

    /// <summary>The E.164 form of a fresh number, for member rows a test adds directly.</summary>
    public static string NextE164() => PhoneNumbers.ToE164(NextPhone())!;

    /// <summary>Clerk vouches for this email and phone, as once the person has confirmed both.</summary>
    public static void Vouch(this FakeClerkClient clerk, string clerkId, string email, string phone) =>
        clerk.Contacts[clerkId] = new ClerkContact(email, [PhoneNumbers.ToE164(phone)!]);

    /// <summary>Signs the current agreement (the sample, version 1) as <paramref name="name"/>. Fails the test if the API refuses.</summary>
    public static async Task<JsonElement> SignAgreementAsync(this HttpClient client, string name, CancellationToken ct)
    {
        var res = await client.PostAsJsonAsync("/v1/me/member/agreement", new { version = SampleAgreement.Version, signedName = name }, ct);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct)).RootElement.GetProperty("member");
    }
}
