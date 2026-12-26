using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using JobRotator.Api.Data;
using JobRotator.Api.Domain;
using JobRotator.Api.Services;
using JobRotator.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace JobRotator.Tests.Api;

[Collection(PostgresFixture.Collection)]
public class CredentialsTests(ApiFactory factory, PostgresFixture postgres) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync()
    {
        await postgres.ResetAsync();
        factory.Clerk.Clear();
        factory.Mailer.Clear();
        factory.Storage.Clear();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient As(string clerkId) => factory.CreateClient().SignedInAs(clerkId);

    private static readonly byte[] Pdf = [.. "%PDF-1.7\n"u8, .. new byte[200]];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. new byte[50]];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, .. new byte[50]];

    private static object NewCredential(string name = "Food Handler Certificate") => new
    {
        kind = "certificate",
        name,
        issuer = "Toronto Public Health",
        year = "2024",
        expires = "2030-01-31",
    };

    private async Task<Guid> AddCredentialAsync(HttpClient client, string name = "Food Handler Certificate")
    {
        var res = await client.PostAsJsonAsync("/v1/me/credentials", NewCredential(name), Ct);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await Body(res)).GetProperty("credential").GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> Body(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct)).RootElement;

    private static MultipartFormDataContent File(byte[] bytes, string fileName = "proof.pdf", string contentType = "application/pdf", string field = "file")
    {
        var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return new MultipartFormDataContent { { part, field, fileName } };
    }

    private async Task SeedMemberAsync(string clerkId) => await factory.SeedAccountAsync(clerkId, Role.Member);

    [Fact]
    public async Task Add_credential_returns_it_unverified_without_proof()
    {
        await SeedMemberAsync("m1");
        var res = await As("m1").PostAsJsonAsync("/v1/me/credentials", NewCredential(), Ct);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var c = (await Body(res)).GetProperty("credential");
        Assert.Equal("Food Handler Certificate", c.GetProperty("name").GetString());
        Assert.False(c.GetProperty("verified").GetBoolean());
        Assert.Equal(JsonValueKind.Null, c.GetProperty("proof").ValueKind);
    }

    [Fact]
    public async Task Editing_a_credential_keeps_its_proof_and_sends_it_back_for_checking()
    {
        await SeedMemberAsync("m1");
        var client = As("m1");
        var id = await AddCredentialAsync(client);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/v1/me/credentials/{id}/proof", File(Pdf), Ct)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Credentials.ExecuteUpdateAsync(s => s.SetProperty(c => c.Verified, true), Ct);

        var res = await client.PatchAsJsonAsync($"/v1/me/credentials/{id}", new
        {
            kind = "certificate", name = " Food Handler Certificate ", issuer = "Toronto Public Health", year = "2025", expires = (string?)null,
        }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var c = (await Body(res)).GetProperty("credential");
        Assert.Equal(id, c.GetProperty("id").GetGuid());
        Assert.Equal("Food Handler Certificate", c.GetProperty("name").GetString());
        Assert.Equal("2025", c.GetProperty("year").GetString());
        Assert.Equal(JsonValueKind.Null, c.GetProperty("expires").ValueKind);
        Assert.False(c.GetProperty("verified").GetBoolean());
        Assert.Equal("proof.pdf", c.GetProperty("proof").GetProperty("name").GetString());
        Assert.Equal(1, factory.Storage.Count);
    }

    [Fact]
    public async Task Editing_someone_elses_credential_is_404_and_a_bad_edit_is_422()
    {
        await SeedMemberAsync("m1");
        await SeedMemberAsync("m2");
        var id = await AddCredentialAsync(As("m1"));

        Assert.Equal(HttpStatusCode.NotFound, (await As("m2").PatchAsJsonAsync($"/v1/me/credentials/{id}", NewCredential("Stolen"), Ct)).StatusCode);
        var bad = await As("m1").PatchAsJsonAsync($"/v1/me/credentials/{id}", new { kind = "certificate", name = "", issuer = "x", year = "soon" }, Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        Assert.True((await Body(bad)).GetProperty("errors").TryGetProperty("year", out _));
    }

    [Fact]
    public async Task A_certificate_added_with_one_tap_has_no_issuer_or_year_yet()
    {
        await SeedMemberAsync("m1");

        var res = await As("m1").PostAsJsonAsync("/v1/me/credentials", new { kind = "certificate", name = "Smart Serve", issuer = "", year = "", expires = (string?)null }, Ct);

        Assert.True(res.IsSuccessStatusCode, $"{res.StatusCode}");
        var c = (await Body(res)).GetProperty("credential");
        Assert.Equal(("Smart Serve", "", ""), (c.GetProperty("name").GetString(), c.GetProperty("issuer").GetString(), c.GetProperty("year").GetString()));
    }

    [Fact]
    public async Task Invalid_credential_is_422_with_field_errors()
    {
        await SeedMemberAsync("m1");
        var res = await As("m1").PostAsJsonAsync("/v1/me/credentials", new { kind = "certificate", name = "", issuer = "x", year = "soon" }, Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        var body = await Body(res);
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.True(body.GetProperty("errors").TryGetProperty("name", out _));
        Assert.True(body.GetProperty("errors").TryGetProperty("year", out _));
    }

    [Fact]
    public async Task Upload_pdf_proof()
    {
        await SeedMemberAsync("m1");
        var client = As("m1");
        var id = await AddCredentialAsync(client);

        var res = await client.PostAsync($"/v1/me/credentials/{id}/proof", File(Pdf), Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var c = (await Body(res)).GetProperty("credential");
        Assert.Equal("application/pdf", c.GetProperty("proof").GetProperty("type").GetString());
        Assert.Equal("proof.pdf", c.GetProperty("proof").GetProperty("name").GetString());
        Assert.Equal(Pdf.Length, c.GetProperty("proof").GetProperty("size").GetInt64());
        Assert.False(c.GetProperty("verified").GetBoolean());
        Assert.Equal(1, factory.Storage.Count);
    }

    [Fact]
    public async Task Upload_stores_under_a_server_generated_key_not_the_file_name()
    {
        await SeedMemberAsync("m1");
        var client = As("m1");
        var id = await AddCredentialAsync(client);

        var res = await client.PostAsync($"/v1/me/credentials/{id}/proof", File(Png, "../../etc/passwd.png", "image/png"), Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var row = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Credentials.AsNoTracking().SingleAsync(Ct);
        Assert.StartsWith($"proof/{row.MemberId}/{id}/", row.ProofKey);
        Assert.DoesNotContain("passwd", row.ProofKey);
        Assert.DoesNotContain("..", row.ProofKey);
        Assert.Equal("image/png", row.ProofType);
        Assert.Equal("passwd.png", row.ProofName);
    }

    [Fact]
    public async Task Jpeg_is_accepted_whatever_the_client_calls_it()
    {
        await SeedMemberAsync("m1");
        var client = As("m1");
        var id = await AddCredentialAsync(client);

        var res = await client.PostAsync($"/v1/me/credentials/{id}/proof", File(Jpeg, "scan.png", "application/octet-stream"), Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("image/jpeg", (await Body(res)).GetProperty("credential").GetProperty("proof").GetProperty("type").GetString());
    }

    [Fact]
    public async Task Renamed_exe_is_rejected()
    {
        await SeedMemberAsync("m1");
        var client = As("m1");
        var id = await AddCredentialAsync(client);

        var res = await client.PostAsync($"/v1/me/credentials/{id}/proof", File([.. "MZ"u8, .. new byte[200]], "proof.pdf", "application/pdf"), Ct);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        var body = await Body(res);
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.Equal("Proof must be a PDF, JPEG or PNG.", body.GetProperty("message").GetString());
        Assert.Equal(0, factory.Storage.Count);
    }

    [Fact]
    public async Task Docx_is_not_accepted_as_proof()
    {
        await SeedMemberAsync("m1");
        var client = As("m1");
        var id = await AddCredentialAsync(client);

        var res = await client.PostAsync($"/v1/me/credentials/{id}/proof", File([0x50, 0x4B, 0x03, 0x04, .. new byte[50]], "proof.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document"), Ct);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Equal(0, factory.Storage.Count);
    }

    [Fact]
    public async Task Empty_file_and_missing_file_are_422()
    {
        await SeedMemberAsync("m1");
        var client = As("m1");
        var id = await AddCredentialAsync(client);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PostAsync($"/v1/me/credentials/{id}/proof", File([]), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PostAsync($"/v1/me/credentials/{id}/proof", File(Pdf, field: "other"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PostAsync($"/v1/me/credentials/{id}/proof", new StringContent("{}", Encoding.UTF8, "application/json"), Ct)).StatusCode);
        Assert.Equal(0, factory.Storage.Count);
    }

    [Fact]
    public async Task Six_megabytes_is_413()
    {
        await SeedMemberAsync("m1");
        var client = As("m1");
        var id = await AddCredentialAsync(client);

        var res = await client.PostAsync($"/v1/me/credentials/{id}/proof", File([.. "%PDF-"u8, .. new byte[6 * 1024 * 1024]]), Ct);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, res.StatusCode);
        var body = await Body(res);
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.Equal("Files must be 5 MB or smaller.", body.GetProperty("message").GetString());
        Assert.Equal(0, factory.Storage.Count);
    }

    [Fact]
    public async Task Far_larger_upload_is_also_413_not_buffered()
    {
        await SeedMemberAsync("m1");
        var client = As("m1");
        var id = await AddCredentialAsync(client);

        var res = await client.PostAsync($"/v1/me/credentials/{id}/proof", File([.. "%PDF-"u8, .. new byte[20 * 1024 * 1024]]), Ct);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, res.StatusCode);
        Assert.Equal("Files must be 5 MB or smaller.", (await Body(res)).GetProperty("message").GetString());
    }

    [Fact]
    public async Task Exactly_five_megabytes_is_accepted()
    {
        await SeedMemberAsync("m1");
        var client = As("m1");
        var id = await AddCredentialAsync(client);

        var res = await client.PostAsync($"/v1/me/credentials/{id}/proof", File([.. "%PDF-"u8, .. new byte[5 * 1024 * 1024 - 5]]), Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    [Fact]
    public async Task Cannot_touch_another_members_credential()
    {
        await SeedMemberAsync("m1");
        await SeedMemberAsync("m2");
        var id = await AddCredentialAsync(As("m1"));
        var other = As("m2");

        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/v1/me/credentials/{id}/proof", File(Pdf), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"/v1/me/credentials/{id}", Ct)).StatusCode);
        Assert.Equal(0, factory.Storage.Count);

        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Credentials.CountAsync(Ct));
    }

    [Fact]
    public async Task New_proof_clears_verified_and_replaces_the_old_file()
    {
        await SeedMemberAsync("m1");
        var client = As("m1");
        var id = await AddCredentialAsync(client);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/v1/me/credentials/{id}/proof", File(Pdf), Ct)).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Credentials.ExecuteUpdateAsync(s => s.SetProperty(c => c.Verified, true), Ct);
        }

        var res = await client.PostAsync($"/v1/me/credentials/{id}/proof", File(Png, "new.png", "image/png"), Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.False((await Body(res)).GetProperty("credential").GetProperty("verified").GetBoolean());
        Assert.Equal(1, factory.Storage.Count);
    }

    [Fact]
    public async Task Delete_removes_the_credential_and_its_file()
    {
        await SeedMemberAsync("m1");
        var client = As("m1");
        var id = await AddCredentialAsync(client);
        await client.PostAsync($"/v1/me/credentials/{id}/proof", File(Pdf), Ct);

        var res = await client.DeleteAsync($"/v1/me/credentials/{id}", Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(0, factory.Storage.Count);
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Credentials.CountAsync(Ct));
    }

    [Fact]
    public async Task Only_members_can_use_the_credential_routes()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PostAsJsonAsync("/v1/me/credentials", NewCredential(), Ct)).StatusCode);
        await factory.SeedAccountAsync("e1", Role.Employer);
        Assert.Equal(HttpStatusCode.Forbidden, (await As("e1").PostAsJsonAsync("/v1/me/credentials", NewCredential(), Ct)).StatusCode);
    }

    [Theory]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D }, "application/pdf")]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE1 }, "image/jpeg")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, "image/png")]
    [InlineData(new byte[] { 0x50, 0x4B, 0x03, 0x04 }, "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46 }, null)]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, null)]
    [InlineData(new byte[] { 0x4D, 0x5A, 0x90, 0x00 }, null)]
    [InlineData(new byte[] { }, null)]
    public void Sniffer_reads_magic_bytes(byte[] head, string? expected)
    {
        Assert.Equal(expected, FileSniffer.Detect(head));
    }
}
