using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Services;
using JobRotator.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace JobRotator.Tests.Api;

[Collection(PostgresFixture.Collection)]
public class FormsTests(ApiFactory factory, PostgresFixture postgres) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string Admin = "admin_1";
    private const string StartupSuccess = "Thank you. We will be in touch soon to talk about your business.";

    public async ValueTask InitializeAsync()
    {
        await postgres.ResetAsync();
        factory.Clerk.Clear();
        factory.Mailer.Clear();
        factory.Storage.Clear();
        await factory.SeedAccountAsync(Admin, Role.Admin);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly byte[] Pdf = [.. "%PDF-1.7\n"u8, .. new byte[200]];
    private static readonly byte[] Docx = Zip(("[Content_Types].xml", WordTypes), ("word/document.xml", "<w:document/>"));

    private const string WordTypes =
        "<Types><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/></Types>";

    /// <summary>A zip with these parts, the way Word writes a document.</summary>
    private static byte[] Zip(params (string Name, string Text)[] parts)
    {
        using var buffer = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(buffer, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text) in parts)
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open());
                w.Write(text);
            }
        return buffer.ToArray();
    }
    private static readonly byte[] Exe = [.. "MZ"u8, 0x90, 0x00, .. new byte[200]];

    private static async Task<JsonElement> Body(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct)).RootElement;

    private async Task<T> InDb<T>(Func<AppDbContext, Task<T>> read)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task<List<SubmissionEntity>> Submissions() => InDb(db => db.Submissions.AsNoTracking().ToListAsync(Ct));

    private Task<List<ApplicationEntity>> Applications() => InDb(db => db.Applications.AsNoTracking().ToListAsync(Ct));

    private static object Startup(object? extra = null) => Merge(new Dictionary<string, object?>
    {
        ["name"] = "Ada Founder",
        ["email"] = "ada@example.test",
        ["business"] = "Ada Bakes",
        ["stage"] = "Getting started",
        ["need"] = "A business plan",
        ["message"] = "Hello <b>there</b>",
    }, extra);

    private static Dictionary<string, object?> Merge(Dictionary<string, object?> baseFields, object? extra)
    {
        if (extra is IDictionary<string, object?> more) foreach (var (k, v) in more) baseFields[k] = v;
        return baseFields;
    }

    private async Task<Guid> SeedJobAsync(OpeningStatus status = OpeningStatus.Open)
    {
        var employer = Guid.NewGuid();
        var opening = Guid.NewGuid();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Employers.Add(new EmployerEntity { Id = employer, Name = "Lumen Kitchens", Contact = "Sam", Email = $"{employer:N}@example.test", Location = Location.Toronto, Joined = DateTimeOffset.UtcNow });
        db.Openings.Add(new OpeningEntity
        {
            Id = opening,
            EmployerId = employer,
            Title = "Line cook cover",
            Field = Category.Culinary,
            Kind = WorkKind.Cover,
            Location = Location.Toronto,
            Workplace = Workplace.OnSite,
            Hours = OpeningHours.Full,
            Start = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10),
            PayAmount = 2000,
            PayPeriod = PayPeriod.Hour,
            Spots = 1,
            Status = status,
            Posted = DateTimeOffset.UtcNow,
            Origin = Origin.Posted,
        });
        await db.SaveChangesAsync(Ct);
        return opening;
    }

    private static MultipartFormDataContent ApplyForm(Guid jobId, byte[]? cv, string cvName = "cv.pdf", Dictionary<string, string>? set = null)
    {
        var form = new MultipartFormDataContent();
        var fields = new Dictionary<string, string>
        {
            ["jobId"] = jobId.ToString(),
            ["name"] = "Ada Member",
            ["email"] = "ada@example.test",
            ["phone"] = "416-555-0100",
            ["coverNote"] = "I can start Monday.",
            ["consent"] = "on",
            ["cvSource"] = "upload",
        };
        if (set is not null) foreach (var (k, v) in set) fields[k] = v;
        foreach (var (k, v) in fields) form.Add(new StringContent(v), k);
        if (cv is not null)
        {
            var part = new ByteArrayContent(cv);
            part.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(part, "cv", cvName);
        }
        return form;
    }

    private const string BuiltCv = """
        {"name":"Ada Member","headline":"Line cook","email":"","phone":"","location":"Toronto","summary":"",
         "experience":[{"role":"Cook","company":"Lumen","dates":"2020","details":""}],
         "education":[{"qualification":"","school":"","year":""}],"skills":"knife work"}
        """;

    // ---- forms ----

    [Fact]
    public async Task Startup_form_saves_then_emails()
    {
        var res = await factory.CreateClient().PostAsJsonAsync("/v1/forms/startup", Startup(), Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await Body(res);
        Assert.True(body.GetProperty("ok").GetBoolean());
        Assert.Equal(StartupSuccess, body.GetProperty("message").GetString());

        var row = Assert.Single(await Submissions());
        Assert.Equal("startup", row.Kind);
        Assert.True(row.EmailSent);
        Assert.Contains("Ada Bakes", row.Payload);

        var mail = Assert.Single(factory.Mailer.Sent);
        Assert.StartsWith("Startup help: ", mail.Subject);
        Assert.Equal("Startup help: Ada Bakes (A business plan)", mail.Subject);
        Assert.Equal([ApiFactory.ContactInbox], mail.To);
        Assert.Equal("ada@example.test", mail.ReplyTo);
        // What a visitor typed is escaped, never markup.
        Assert.Contains("Hello &lt;b&gt;there&lt;/b&gt;", mail.Html);
        Assert.Contains("Stage: Getting started", mail.Text);
    }

    [Fact]
    public async Task Submission_kept_when_email_fails()
    {
        await using var failing = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IMailer, FailingMailer>()));

        var res = await failing.CreateClient().PostAsJsonAsync("/v1/forms/startup", Startup(), Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True((await Body(res)).GetProperty("ok").GetBoolean());
        var row = Assert.Single(await Submissions());
        Assert.False(row.EmailSent);
    }

    [Fact]
    public async Task Honeypot_saves_nothing()
    {
        var client = factory.CreateClient();
        var json = await client.PostAsJsonAsync("/v1/forms/startup", Startup(new Dictionary<string, object?> { ["jr_hp"] = "http://spam.test" }), Ct);

        // A bot is told it worked, even with an invalid body.
        Assert.Equal(HttpStatusCode.OK, json.StatusCode);
        Assert.Equal(StartupSuccess, (await Body(json)).GetProperty("message").GetString());
        var bogus = await client.PostAsJsonAsync("/v1/forms/contact", new { jr_hp = "x" }, Ct);
        Assert.Equal(HttpStatusCode.OK, bogus.StatusCode);

        var apply = await client.PostAsync("/v1/applications", ApplyForm(await SeedJobAsync(), Pdf, set: new() { ["jr_hp"] = "x" }), Ct);
        Assert.Equal(HttpStatusCode.OK, apply.StatusCode);

        Assert.Empty(await Submissions());
        Assert.Empty(await Applications());
        Assert.Empty(factory.Mailer.Sent);
        Assert.Equal(0, factory.Storage.Count);
    }

    [Fact]
    public async Task Subscribe_is_saved_without_a_team_email()
    {
        var res = await factory.CreateClient().PostAsJsonAsync("/v1/forms/subscribe", new { email = "fan@example.test" }, Ct);

        Assert.Equal("You are on the list. New roles will land in your inbox.", (await Body(res)).GetProperty("message").GetString());
        var row = Assert.Single(await Submissions());
        Assert.Equal("subscribe", row.Kind);
        Assert.False(row.EmailSent);
        Assert.Empty(factory.Mailer.Sent);
    }

    [Fact]
    public async Task Each_form_checks_its_fields_with_the_sites_messages()
    {
        var client = factory.CreateClient();

        var contact = await client.PostAsJsonAsync("/v1/forms/contact", new { name = "A", email = "nope", message = "short" }, Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, contact.StatusCode);
        var c = await Body(contact);
        Assert.False(c.GetProperty("ok").GetBoolean());
        Assert.Equal("Please check the highlighted fields.", c.GetProperty("message").GetString());
        Assert.Equal("Please enter your full name.", c.GetProperty("errors").GetProperty("name").GetString());
        Assert.Equal("Please enter a valid email address.", c.GetProperty("errors").GetProperty("email").GetString());
        Assert.Equal("Tell us a little more (at least 10 characters).", c.GetProperty("errors").GetProperty("message").GetString());

        var sponsor = await Body(await client.PostAsJsonAsync("/v1/forms/sponsor", new { company = "X", contactName = "Sam Sponsor", email = "s@example.test", interest = "Other" }, Ct));
        Assert.Equal("Please enter your company name.", sponsor.GetProperty("errors").GetProperty("company").GetString());
        Assert.Equal("Choose what you are interested in.", sponsor.GetProperty("errors").GetProperty("interest").GetString());

        var startup = await Body(await client.PostAsJsonAsync("/v1/forms/startup", Startup(new Dictionary<string, object?> { ["stage"] = "x", ["need"] = null }), Ct));
        Assert.Equal("Choose where you are now.", startup.GetProperty("errors").GetProperty("stage").GetString());
        Assert.Equal("Choose what you need help with.", startup.GetProperty("errors").GetProperty("need").GetString());

        Assert.Empty(await Submissions());
        Assert.Empty(factory.Mailer.Sent);
    }

    [Theory]
    [InlineData("0", "At least 1 person.")]
    [InlineData("", "At least 1 person.")]
    [InlineData("501", "For more than 500 people, tell us in the message.")]
    [InlineData("2.5", "Enter a whole number.")]
    [InlineData("many", "Enter a number of people.")]
    public async Task Talent_headcount_follows_the_site_rules(string headcount, string message)
    {
        var res = await factory.CreateClient().PostAsJsonAsync("/v1/forms/talent",
            new { company = "Lumen Kitchens", contactName = "Sam Hiring", email = "sam@example.test", role = "Cook", headcount }, Ct);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Equal(message, (await Body(res)).GetProperty("errors").GetProperty("headcount").GetString());
    }

    [Fact]
    public async Task Talent_request_accepts_text_or_a_number_and_emails_the_team()
    {
        var client = factory.CreateClient();
        var asText = await client.PostAsJsonAsync("/v1/forms/talent",
            new { company = "Lumen Kitchens", contactName = "Sam Hiring", email = "sam@example.test", role = "Cook", headcount = "3" }, Ct);
        var asNumber = await client.PostAsJsonAsync("/v1/forms/talent",
            new { company = "Lumen Kitchens", contactName = "Sam Hiring", email = "sam@example.test", role = "Cook", headcount = 3 }, Ct);

        Assert.Equal(HttpStatusCode.OK, asText.StatusCode);
        Assert.Equal(HttpStatusCode.OK, asNumber.StatusCode);
        Assert.All(factory.Mailer.Sent, m => Assert.Equal("Talent request: 3 × Cook for Lumen Kitchens", m.Subject));
        Assert.Equal(2, (await Submissions()).Count(s => s.Kind == "talent" && s.EmailSent));
    }

    [Fact]
    public async Task Contact_and_sponsor_email_the_team_with_the_sites_subjects()
    {
        var client = factory.CreateClient();
        await client.PostAsJsonAsync("/v1/forms/contact", new { name = "Ada Reader", email = "ada@example.test", message = "A longer question for you." }, Ct);
        await client.PostAsJsonAsync("/v1/forms/sponsor", new { company = "Lumen Kitchens", contactName = "Sam Sponsor", email = "s@example.test", interest = "Sponsor a programme" }, Ct);

        var subjects = factory.Mailer.Sent.Select(m => m.Subject).ToList();
        Assert.Contains("New message from Ada Reader", subjects);
        Assert.Contains("Sponsorship enquiry: Lumen Kitchens (Sponsor a programme)", subjects);
        Assert.Contains("Budget: Not given", factory.Mailer.Sent.Single(m => m.Subject.StartsWith("Sponsorship", StringComparison.Ordinal)).Text);
    }

    [Fact]
    public async Task Malformed_json_is_an_envelope()
    {
        var res = await factory.CreateClient().PostAsync("/v1/forms/contact", new StringContent("{nope", Encoding.UTF8, "application/json"), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.False((await Body(res)).GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task Too_many_posts_from_one_address_get_a_429_envelope()
    {
        await using var strict = factory.WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?> { ["FORMS_PER_MINUTE"] = "3" })));
        var client = strict.CreateClient();

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 5; i++)
            statuses.Add((await client.PostAsJsonAsync("/v1/forms/subscribe", new { email = $"fan{i}@example.test" }, Ct)).StatusCode);

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests], statuses);
        var limited = await client.PostAsJsonAsync("/v1/forms/subscribe", new { email = "again@example.test" }, Ct);
        Assert.False((await Body(limited)).GetProperty("ok").GetBoolean());
        Assert.Contains("Too many requests", (await Body(limited)).GetProperty("message").GetString());
    }

    // ---- applications ----

    [Fact]
    public async Task Application_stores_the_canonical_job_id_whatever_spelling_was_sent()
    {
        var job = await SeedJobAsync();

        var res = await factory.CreateClient().PostAsync("/v1/applications",
            ApplyForm(job, Pdf, set: new() { ["jobId"] = job.ToString("B").ToUpperInvariant() }), Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(job.ToString(), Assert.Single(await Applications()).JobId);
    }

    [Fact]
    public async Task Application_with_a_cv_file_is_stored_and_emailed_with_the_attachment()
    {
        var job = await SeedJobAsync();

        var res = await factory.CreateClient().PostAsync("/v1/applications", ApplyForm(job, Pdf), Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("Application sent. We will be in touch if your profile is a match.", (await Body(res)).GetProperty("message").GetString());
        var row = Assert.Single(await Applications());
        Assert.Equal(job.ToString(), row.JobId);
        Assert.StartsWith("cv/", row.CvKey);
        Assert.Null(row.BuiltCv);
        Assert.Equal("application/pdf", factory.Storage.Get(row.CvKey!)!.Value.ContentType);

        var mail = Assert.Single(factory.Mailer.Sent);
        Assert.Equal("Application: Line cook cover from Ada Member", mail.Subject);
        Assert.Contains("Role: Line cook cover, Lumen Kitchens (Toronto)", mail.Text);
        Assert.Contains("CV: Attached: cv-ada-member.pdf (uploaded as \"cv.pdf\")", mail.Text);
        var attachment = Assert.Single(mail.Attachments);
        Assert.Equal("cv-ada-member.pdf", attachment.FileName);
        Assert.Equal(Pdf, attachment.Content);
    }

    [Fact]
    public async Task The_attachment_is_named_from_its_bytes_not_by_the_uploader()
    {
        var res = await factory.CreateClient().PostAsync("/v1/applications", ApplyForm(await SeedJobAsync(), Pdf, "invoice.pdf.exe"), Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var mail = Assert.Single(factory.Mailer.Sent);
        Assert.Equal("cv-ada-member.pdf", Assert.Single(mail.Attachments).FileName);
    }

    [Theory]
    [InlineData("macros")]
    [InlineData("docm")]
    [InlineData("activex")]
    [InlineData("not-word")]
    [InlineData("broken")]
    public async Task A_zip_that_is_not_a_plain_word_document_is_refused(string kind)
    {
        byte[] file = kind switch
        {
            "macros" => Zip(("[Content_Types].xml", WordTypes), ("word/document.xml", "<w:document/>"), ("word/vbaProject.bin", "x")),
            "docm" => Zip(("[Content_Types].xml", WordTypes.Replace("document.main+xml", "document.macroEnabled.main+xml")), ("word/document.xml", "<w:document/>")),
            "activex" => Zip(("[Content_Types].xml", WordTypes), ("word/document.xml", "<w:document/>"), ("word/activeX/activeX1.xml", "<ax/>")),
            "not-word" => Zip(("payload.exe", "MZ")),
            _ => [0x50, 0x4B, 0x03, 0x04, .. new byte[200]],
        };

        var res = await factory.CreateClient().PostAsync("/v1/applications", ApplyForm(await SeedJobAsync(), file, "resume.docx"), Ct);

        Assert.Equal((HttpStatusCode)422, res.StatusCode);
        Assert.Empty(await Applications());
        Assert.Empty(factory.Mailer.Sent);
    }

    [Theory]
    [InlineData("Ada Lovelace", "application/pdf", "cv-ada-lovelace.pdf")]
    [InlineData("  José  Ñúñez-Smith ", "application/pdf", "cv-jose-nunez-smith.pdf")]
    [InlineData("../../etc", FileSniffer.Docx, "cv-etc.docx")]
    [InlineData("李", "application/pdf", "cv.pdf")]
    public void Attachment_names_are_plain(string applicant, string type, string expected) =>
        Assert.Equal(expected, JobRotator.Api.Endpoints.FormsEndpoints.AttachmentName(applicant, type));

    [Fact]
    public async Task Application_accepts_a_docx_by_its_bytes_whatever_it_is_called()
    {
        var res = await factory.CreateClient().PostAsync("/v1/applications", ApplyForm(await SeedJobAsync(), Docx, "resume.docx"), Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var row = Assert.Single(await Applications());
        Assert.Equal(FileSniffer.Docx, factory.Storage.Get(row.CvKey!)!.Value.ContentType);
    }

    [Fact]
    public async Task Application_with_the_cv_builder_keeps_the_built_cv_and_no_file()
    {
        var res = await factory.CreateClient().PostAsync("/v1/applications",
            ApplyForm(await SeedJobAsync(), null, set: new() { ["cvSource"] = "builder", ["builtCv"] = BuiltCv }), Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var row = Assert.Single(await Applications());
        Assert.Null(row.CvKey);
        Assert.Equal("Ada Member", JsonDocument.Parse(row.BuiltCv!).RootElement.GetProperty("name").GetString());
        Assert.Equal(0, factory.Storage.Count);
        var mail = Assert.Single(factory.Mailer.Sent);
        Assert.Contains("CV: Built with the CV builder. Line cook Experience: Cook at Lumen.", mail.Text);
        Assert.Empty(mail.Attachments);
    }

    [Fact]
    public async Task Application_with_an_unreadable_built_cv_is_422()
    {
        var res = await factory.CreateClient().PostAsync("/v1/applications",
            ApplyForm(await SeedJobAsync(), null, set: new() { ["cvSource"] = "builder", ["builtCv"] = """{"name":"A"}""" }), Ct);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Equal("Your built CV could not be read. Please open the CV builder and check it.",
            (await Body(res)).GetProperty("errors").GetProperty("cv").GetString());
        Assert.Empty(await Applications());
    }

    [Fact] // Review Focus 4
    public async Task Application_with_renamed_exe_is_422()
    {
        var res = await factory.CreateClient().PostAsync("/v1/applications", ApplyForm(await SeedJobAsync(), Exe, "cv.pdf"), Ct);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        var body = await Body(res);
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.Equal("Your CV must be a PDF or DOCX file.", body.GetProperty("errors").GetProperty("cv").GetString());
        Assert.Empty(await Applications());
        Assert.Equal(0, factory.Storage.Count);
        Assert.Empty(factory.Mailer.Sent);
    }

    [Fact] // Review Focus 4, and the Task 1 carry: the 413 envelope comes out of the real pipeline
    public async Task Application_with_a_6_mb_cv_is_a_413_envelope_and_stores_nothing()
    {
        var big = new byte[6 * 1024 * 1024];
        Pdf.CopyTo(big, 0);

        var res = await factory.CreateClient().PostAsync("/v1/applications", ApplyForm(await SeedJobAsync(), big), Ct);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, res.StatusCode);
        var body = await Body(res);
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.Equal("Your CV must be 5 MB or smaller.", body.GetProperty("message").GetString());
        Assert.Empty(await Applications());
        Assert.Equal(0, factory.Storage.Count);
    }

    [Fact]
    public async Task Application_checks_its_fields_and_the_job()
    {
        var client = factory.CreateClient();
        var job = await SeedJobAsync();

        var bad = await client.PostAsync("/v1/applications",
            ApplyForm(job, null, set: new() { ["phone"] = "abc", ["consent"] = "", ["email"] = "nope" }), Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        var errors = (await Body(bad)).GetProperty("errors");
        Assert.Equal("Please enter a valid phone number.", errors.GetProperty("phone").GetString());
        Assert.Equal("Please confirm we can share your details with the employer.", errors.GetProperty("consent").GetString());
        Assert.Equal("Please enter a valid email address.", errors.GetProperty("email").GetString());
        Assert.Equal("Please attach your CV.", errors.GetProperty("cv").GetString());

        foreach (var id in new[] { Guid.NewGuid().ToString(), "not-a-guid" })
        {
            var gone = await client.PostAsync("/v1/applications", ApplyForm(job, Pdf, set: new() { ["jobId"] = id }), Ct);
            Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
            Assert.Equal("That job is no longer available.", (await Body(gone)).GetProperty("message").GetString());
        }

        var closed = await client.PostAsync("/v1/applications", ApplyForm(await SeedJobAsync(OpeningStatus.Filled), Pdf), Ct);
        Assert.Equal(HttpStatusCode.NotFound, closed.StatusCode);
        Assert.Empty(await Applications());
        Assert.Equal(0, factory.Storage.Count);
    }

    [Fact]
    public async Task Application_without_a_form_body_is_an_envelope()
    {
        var res = await factory.CreateClient().PostAsJsonAsync("/v1/applications", new { jobId = "x" }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.False((await Body(res)).GetProperty("ok").GetBoolean());
    }

    // ---- staff ----

    [Fact]
    public async Task Cv_read_is_logged()
    {
        await factory.CreateClient().PostAsync("/v1/applications", ApplyForm(await SeedJobAsync(), Pdf), Ct);
        var application = Assert.Single(await Applications());

        var res = await factory.CreateClient().SignedInAs(Admin).GetAsync($"/v1/admin/applications/{application.Id}/cv", Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var url = (await Body(res)).GetProperty("url").GetString()!;
        Assert.Contains($"cv/{application.Id}", url);
        var expires = long.Parse(url[(url.IndexOf("expires=", StringComparison.Ordinal) + 8)..]);
        Assert.InRange((DateTimeOffset.FromUnixTimeSeconds(expires) - DateTimeOffset.UtcNow).TotalSeconds, 240, 301);

        var audit = Assert.Single(await InDb(db => db.AuditLog.AsNoTracking().ToListAsync(Ct)));
        Assert.Equal(Admin, audit.ActorClerkId);
        Assert.Equal("cv.read", audit.Action);
        Assert.Equal(application.Id.ToString(), audit.Target);
    }

    [Fact]
    public async Task Cv_link_is_404_for_a_built_cv_and_writes_no_audit_row()
    {
        await factory.CreateClient().PostAsync("/v1/applications", ApplyForm(await SeedJobAsync(), null, set: new() { ["cvSource"] = "builder", ["builtCv"] = BuiltCv }), Ct);
        var application = Assert.Single(await Applications());

        var res = await factory.CreateClient().SignedInAs(Admin).GetAsync($"/v1/admin/applications/{application.Id}/cv", Ct);

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Empty(await InDb(db => db.AuditLog.AsNoTracking().ToListAsync(Ct)));
    }

    [Fact]
    public async Task Only_admins_read_submissions_and_applications()
    {
        await factory.SeedAccountAsync("member_1", Role.Member);
        var anon = factory.CreateClient();
        var member = factory.CreateClient().SignedInAs("member_1");
        var id = Guid.NewGuid();

        foreach (var path in new[] { "/v1/admin/submissions", "/v1/admin/applications", $"/v1/admin/applications/{id}/cv" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync(path, Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync(path, Ct)).StatusCode);
        }
    }

    [Fact]
    public async Task Admin_lists_submissions_by_kind_and_applications()
    {
        var client = factory.CreateClient();
        await client.PostAsJsonAsync("/v1/forms/startup", Startup(), Ct);
        await client.PostAsJsonAsync("/v1/forms/subscribe", new { email = "fan@example.test" }, Ct);
        await client.PostAsync("/v1/applications", ApplyForm(await SeedJobAsync(), Pdf), Ct);
        var admin = factory.CreateClient().SignedInAs(Admin);

        var all = (await Body(await admin.GetAsync("/v1/admin/submissions", Ct))).GetProperty("submissions");
        Assert.Equal(2, all.GetArrayLength());

        var startups = (await Body(await admin.GetAsync("/v1/admin/submissions?kind=startup", Ct))).GetProperty("submissions");
        var one = Assert.Single(startups.EnumerateArray());
        Assert.Equal("startup", one.GetProperty("kind").GetString());
        Assert.True(one.GetProperty("emailSent").GetBoolean());
        Assert.Equal("Ada Bakes", one.GetProperty("payload").GetProperty("business").GetString());

        var bad = await admin.GetAsync("/v1/admin/submissions?kind=bogus", Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);

        var apps = (await Body(await admin.GetAsync("/v1/admin/applications", Ct))).GetProperty("applications");
        var app = Assert.Single(apps.EnumerateArray());
        Assert.Equal("Ada Member", app.GetProperty("name").GetString());
        Assert.True(app.GetProperty("hasCvFile").GetBoolean());
    }

    private sealed class FailingMailer : IMailer
    {
        public Task SendAsync(MailMessage m, CancellationToken ct) => throw new InvalidOperationException("mail is down");
    }
}
