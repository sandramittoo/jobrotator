using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace JobRotator.Tests.Infrastructure;

/// <summary>
/// Mints Clerk-shaped session tokens signed with a key made for this test run, so no test calls Clerk.
/// <see cref="ApiFactory"/> makes the API trust <see cref="SigningKey"/> and <see cref="Issuer"/>.
/// </summary>
public static class TestTokens
{
    public const string Issuer = "https://clerk.test";

    private static readonly RSA Rsa = RSA.Create(2048);

    public static RsaSecurityKey SigningKey { get; } = new(Rsa) { KeyId = "test-key" };

    /// <summary>Public half only; this is what the API is given to verify with.</summary>
    public static RsaSecurityKey VerificationKey { get; } = new(Rsa.ExportParameters(false)) { KeyId = "test-key" };

    /// <param name="azp">The site the token was issued to: ours unless a test says otherwise; null leaves it out.</param>
    public static string For(
        string clerkId,
        string? email = null,
        string? azp = ApiFactory.AllowedOrigin,
        DateTimeOffset? expires = null,
        string alg = "RS256",
        string issuer = Issuer,
        DateTimeOffset? notBefore = null,
        SecurityKey? signWith = null)
    {
        var now = DateTimeOffset.UtcNow;
        var exp = expires ?? now.AddMinutes(5);
        var issuedAt = (exp < now ? exp : now).AddMinutes(-1);

        var claims = new Dictionary<string, object> { ["sub"] = clerkId };
        if (email is not null) claims["email"] = email;
        if (azp is not null) claims["azp"] = azp;

        // HS256 is signed with a key made on the spot; the API must refuse it whatever its key is.
        SecurityKey key = signWith ?? (alg == "RS256" ? SigningKey : new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)) { KeyId = "test-key" });
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Claims = claims,
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = (notBefore ?? issuedAt).UtcDateTime,
            Expires = exp.UtcDateTime,
            SigningCredentials = new SigningCredentials(key, alg),
        });
    }

    /// <summary>Attaches a valid token for <paramref name="clerkId"/> (azp = the allowed site origin).</summary>
    public static HttpClient SignedInAs(this HttpClient client, string clerkId, string? email = null)
    {
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", For(clerkId, email, azp: ApiFactory.AllowedOrigin));
        return client;
    }

    public static HttpClient WithBearer(this HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
