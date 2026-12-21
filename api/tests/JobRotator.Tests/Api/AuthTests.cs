using System.Net;
using System.Text.Json;
using JobRotator.Api.Domain;
using JobRotator.Tests.Infrastructure;
using Xunit;

namespace JobRotator.Tests.Api;

[Collection(PostgresFixture.Collection)]
public class AuthTests(ApiFactory factory, PostgresFixture postgres) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string MemberRoute = "/v1/me/member";
    private const string AdminRoute = "/v1/admin/members";

    public ValueTask InitializeAsync() => new(postgres.ResetAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonElement> Body(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct)).RootElement;

    private static async Task AssertEnvelope(HttpResponseMessage res, HttpStatusCode status)
    {
        Assert.Equal(status, res.StatusCode);
        Assert.StartsWith("application/json", res.Content.Headers.ContentType?.MediaType);
        var body = await Body(res);
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.NotEmpty(body.GetProperty("message").GetString()!);
    }

    private async Task<HttpResponseMessage> GetWith(string token, string route = MemberRoute) =>
        await factory.CreateClient().WithBearer(token).GetAsync(route, Ct);

    [Fact]
    public async Task Missing_token_is_401()
    {
        var res = await factory.CreateClient().GetAsync(MemberRoute, Ct);
        await AssertEnvelope(res, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Garbage_token_is_401()
    {
        await AssertEnvelope(await GetWith("not-a-jwt"), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Expired_token_is_401()
    {
        await factory.SeedAccountAsync("user_a", Role.Member);
        var token = TestTokens.For("user_a", expires: DateTimeOffset.UtcNow.AddMinutes(-10));
        await AssertEnvelope(await GetWith(token), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Wrong_issuer_is_401()
    {
        await factory.SeedAccountAsync("user_a", Role.Member);
        var token = TestTokens.For("user_a", issuer: "https://evil.test");
        await AssertEnvelope(await GetWith(token), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Hs256_token_is_401()
    {
        await factory.SeedAccountAsync("user_a", Role.Member);
        var token = TestTokens.For("user_a", alg: "HS256");
        await AssertEnvelope(await GetWith(token), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Rs256_token_signed_by_a_different_key_is_401()
    {
        await factory.SeedAccountAsync("user_a", Role.Member);
        using var other = System.Security.Cryptography.RSA.Create(2048);
        // Same key id as the trusted key, so only the signature itself can give it away.
        var token = TestTokens.For("user_a", signWith: new Microsoft.IdentityModel.Tokens.RsaSecurityKey(other) { KeyId = "test-key" });
        await AssertEnvelope(await GetWith(token), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Token_that_is_not_valid_yet_is_401()
    {
        await factory.SeedAccountAsync("user_a", Role.Member);
        var token = TestTokens.For("user_a", notBefore: DateTimeOffset.UtcNow.AddMinutes(10), expires: DateTimeOffset.UtcNow.AddMinutes(20));
        await AssertEnvelope(await GetWith(token), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Foreign_azp_is_401()
    {
        await factory.SeedAccountAsync("user_a", Role.Member);
        var token = TestTokens.For("user_a", azp: "https://evil.test");
        await AssertEnvelope(await GetWith(token), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Valid_member_token_gets_through()
    {
        await factory.SeedAccountAsync("user_a", Role.Member);
        var res = await factory.CreateClient().SignedInAs("user_a", "a@example.test").GetAsync(MemberRoute, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True((await Body(res)).GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task Token_without_azp_is_401()
    {
        await factory.SeedAccountAsync("user_a", Role.Member);
        await AssertEnvelope(await GetWith(TestTokens.For("user_a", azp: null)), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Member_token_on_admin_route_is_403()
    {
        await factory.SeedAccountAsync("user_a", Role.Member);
        var res = await factory.CreateClient().SignedInAs("user_a").GetAsync(AdminRoute, Ct);
        await AssertEnvelope(res, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Signed_in_user_without_an_account_is_403()
    {
        var res = await factory.CreateClient().SignedInAs("user_new").GetAsync(MemberRoute, Ct);
        await AssertEnvelope(res, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Admin_token_on_admin_route_is_200()
    {
        await factory.SeedAccountAsync("user_root", Role.Admin);
        var res = await factory.CreateClient().SignedInAs("user_root").GetAsync(AdminRoute, Ct);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    [Fact]
    public async Task Admin_is_not_a_member()
    {
        await factory.SeedAccountAsync("user_root", Role.Admin);
        var res = await factory.CreateClient().SignedInAs("user_root").GetAsync(MemberRoute, Ct);
        await AssertEnvelope(res, HttpStatusCode.Forbidden);
    }
}
