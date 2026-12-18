using System.Net;
using System.Text.Json;
using JobRotator.Tests.Infrastructure;
using Xunit;

namespace JobRotator.Tests.Api;

public class HealthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task<JsonElement> Body(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;

    [Fact]
    public async Task Health_reports_ok()
    {
        var res = await factory.CreateClient().GetAsync("/v1/health", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("""{"ok":true,"db":"up"}""", (await Body(res)).GetRawText());
    }

    [Fact]
    public async Task Unknown_route_is_enveloped_404()
    {
        var res = await factory.CreateClient().GetAsync("/v1/nope", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        var body = await Body(res);
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.NotEmpty(body.GetProperty("message").GetString()!);
    }

    [Fact]
    public async Task Wrong_method_is_enveloped_405()
    {
        var res = await factory.CreateClient().DeleteAsync("/v1/health", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, res.StatusCode);
        var body = await Body(res);
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.NotEmpty(body.GetProperty("message").GetString()!);
    }

    [Fact]
    public async Task Cors_allows_only_configured_origins()
    {
        var client = factory.CreateClient();

        var allowed = new HttpRequestMessage(HttpMethod.Get, "/v1/health");
        allowed.Headers.Add("Origin", ApiFactory.AllowedOrigin);
        var allowedRes = await client.SendAsync(allowed, TestContext.Current.CancellationToken);
        Assert.Equal(ApiFactory.AllowedOrigin, Assert.Single(allowedRes.Headers.GetValues("Access-Control-Allow-Origin")));

        var denied = new HttpRequestMessage(HttpMethod.Get, "/v1/health");
        denied.Headers.Add("Origin", "https://evil.test");
        var deniedRes = await client.SendAsync(denied, TestContext.Current.CancellationToken);
        Assert.False(deniedRes.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Theory]
    [InlineData("/__test/conflict", HttpStatusCode.Conflict, "x")]
    [InlineData("/__test/boom", HttpStatusCode.InternalServerError, "Something went wrong. Please try again.")]
    [InlineData("/v1/nope", HttpStatusCode.NotFound, null)]
    public async Task Error_envelopes_still_carry_cors_headers(string path, HttpStatusCode status, string? message)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, path);
        req.Headers.Add("Origin", ApiFactory.AllowedOrigin);
        var res = await factory.CreateClient().SendAsync(req, TestContext.Current.CancellationToken);

        Assert.Equal(status, res.StatusCode);
        var body = await Body(res);
        Assert.False(body.GetProperty("ok").GetBoolean());
        if (message is not null) Assert.Equal(message, body.GetProperty("message").GetString());
        Assert.Equal(ApiFactory.AllowedOrigin, Assert.Single(res.Headers.GetValues("Access-Control-Allow-Origin")));
    }
}
