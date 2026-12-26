using System.Text.Json;
using System.Text.Json.Nodes;
using FluentValidation;
using JobRotator.Api.Auth;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Http;
using JobRotator.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace JobRotator.Api.Endpoints;

/// <summary>A submission as staff see it.</summary>
public record SubmissionView(Guid Id, string Kind, JsonNode? Payload, bool EmailSent, DateTimeOffset CreatedAt);

/// <summary>An application as staff see it. A CV is either an uploaded file (read through its own signed link) or the builder's data.</summary>
public record ApplicationView(
    Guid Id, string JobId, string Name, string Email, string Phone, string CoverNote,
    bool HasCvFile, JsonNode? BuiltCv, DateTimeOffset CreatedAt);

/// <summary>
/// The site's public forms and job applications (ports of src/app/api/*). Anyone may post, so each route is rate limited per
/// address and has a honeypot field. Staff read what came in under /admin.
/// </summary>
public static class FormsEndpoints
{
    public const string RateLimitPolicy = "forms";

    private const int ListLimit = 200;
    internal const string TooLarge = "Your CV must be 5 MB or smaller.";
    internal const string WrongType = "Your CV must be a PDF or DOCX file.";
    internal const string BadBuiltCv = "Your built CV could not be read. Please open the CV builder and check it.";
    private const string ApplicationSent = "Application sent. We will be in touch if your profile is a match.";
    private const string JobGone = "That job is no longer available.";
    private const int MaxFileNameLength = 120;
    private static readonly TimeSpan CvLinkLifetime = TimeSpan.FromMinutes(5);

    private static readonly string[] Kinds = ["contact", "sponsor", "startup", "talent", "subscribe"];

    private static readonly FormSpec<ContactInput> Contact = new(
        "contact", "Thanks for reaching out. We will get back to you soon.",
        i => new() { ["name"] = Trim(i.Name), ["email"] = i.Email, ["message"] = Trim(i.Message) },
        i => new($"New message from {Trim(i.Name)}", [("Name", Trim(i.Name)), ("Email", i.Email), ("Message", Trim(i.Message))], i.Email));

    private static readonly FormSpec<SubscribeInput> Subscribe = new(
        "subscribe", "You are on the list. New roles will land in your inbox.",
        i => new() { ["email"] = i.Email },
        // The site has never emailed the team about a sign-up; the list lives in the submissions table.
        _ => null);

    private static readonly FormSpec<TalentInput> Talent = new(
        "talent", "Request received. A recruiter will follow up to talk through the role.",
        i => new()
        {
            ["company"] = Trim(i.Company),
            ["contactName"] = Trim(i.ContactName),
            ["email"] = i.Email,
            ["role"] = Trim(i.Role),
            ["headcount"] = Headcount(i.Headcount),
            ["message"] = Trim(i.Message),
        },
        i => new(
            $"Talent request: {Headcount(i.Headcount)} × {Trim(i.Role)} for {Trim(i.Company)}",
            [("Company", Trim(i.Company)), ("Contact", Trim(i.ContactName)), ("Email", i.Email), ("Role needed", Trim(i.Role)),
             ("Headcount", Headcount(i.Headcount).ToString()), ("Notes", Trim(i.Message))],
            i.Email));

    private static readonly FormSpec<SponsorInput> Sponsor = new(
        "sponsor", "Thank you. We will be in touch soon to talk about a partnership.",
        i => new()
        {
            ["company"] = Trim(i.Company),
            ["contactName"] = Trim(i.ContactName),
            ["email"] = i.Email,
            ["interest"] = i.Interest,
            ["budget"] = i.Budget,
            ["message"] = Trim(i.Message),
        },
        i => new(
            $"Sponsorship enquiry: {Trim(i.Company)} ({i.Interest})",
            [("Company", Trim(i.Company)), ("Contact", Trim(i.ContactName)), ("Email", i.Email), ("Interested in", i.Interest),
             ("Budget", i.Budget ?? "Not given"), ("Message", Trim(i.Message))],
            i.Email));

    private static readonly FormSpec<StartupInput> Startup = new(
        "startup", "Thank you. We will be in touch soon to talk about your business.",
        i => new()
        {
            ["name"] = Trim(i.Name),
            ["email"] = i.Email,
            ["business"] = Trim(i.Business),
            ["stage"] = i.Stage,
            ["need"] = i.Need,
            ["message"] = Trim(i.Message),
        },
        i => new(
            $"Startup help: {Or(Trim(i.Business), Trim(i.Name) ?? "")} ({i.Need})",
            [("Name", Trim(i.Name)), ("Email", i.Email), ("Business", Or(Trim(i.Business), "Not given")),
             ("Stage", i.Stage), ("Needs help with", i.Need), ("Message", Trim(i.Message))],
            i.Email));

    public static void MapForms(this RouteGroupBuilder v1)
    {
        var forms = v1.MapGroup("/forms").RequireRateLimiting(RateLimitPolicy);
        forms.MapPost("contact", (ContactInput i, FormSubmitter s, CancellationToken ct) => s.SubmitAsync(i, Contact, ct));
        forms.MapPost("subscribe", (SubscribeInput i, FormSubmitter s, CancellationToken ct) => s.SubmitAsync(i, Subscribe, ct));
        forms.MapPost("talent", (TalentInput i, FormSubmitter s, CancellationToken ct) => s.SubmitAsync(i, Talent, ct));
        forms.MapPost("sponsor", (SponsorInput i, FormSubmitter s, CancellationToken ct) => s.SubmitAsync(i, Sponsor, ct));
        forms.MapPost("startup", (StartupInput i, FormSubmitter s, CancellationToken ct) => s.SubmitAsync(i, Startup, ct));

        // Anonymous and token-free, so there is no session for a forged form post to ride on.
        v1.MapPost("/applications", ApplyAsync).RequireRateLimiting(RateLimitPolicy).DisableAntiforgery();

        var admin = v1.MapGroup("/admin").RequireAuthorization(Policies.Admin);
        admin.MapGet("/submissions", ListSubmissionsAsync);
        admin.MapGet("/applications", ListApplicationsAsync);
        admin.MapGet("/applications/{id:guid}/cv", CvLinkAsync);
    }

    private static string? Trim(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

    private static string Or(string? v, string fallback) => v is { Length: > 0 } ? v : fallback;

    /// <summary>The headcount as the number it means, so " 03 " and "3.0" read as 3. Only called after validation.</summary>
    private static int Headcount(string? v) => (int)double.Parse(v!.Trim(), System.Globalization.CultureInfo.InvariantCulture);

    // ---- applications ----

    private static async Task<IResult> ApplyAsync(
        HttpRequest request, AppDbContext db, IStorage storage, FormSubmitter submitter, IValidator<ApplyInput> applyValidator,
        IValidator<BuiltCvInput> cvValidator, TimeProvider time, ILogger<FormSubmitter> log, CancellationToken ct)
    {
        var form = await ReadFormAsync(request, ct);
        if (!string.IsNullOrWhiteSpace(Field(form, "jr_hp"))) return Envelope.Ok(new { message = ApplicationSent });

        var input = new ApplyInput(Field(form, "jobId"), Field(form, "name"), Field(form, "email"), Field(form, "phone"), Field(form, "coverNote"), Field(form, "consent"));
        var errors = ValidationFilter<ApplyInput>.FieldErrors(await applyValidator.ValidateAsync(input, ct));

        // The CV is either an uploaded file or one made in the CV builder.
        string? builtCvJson = null, cvLine = null;
        IFormFile? file = null;
        string? fileType = null;
        if (Field(form, "cvSource") == "builder")
        {
            if (ReadBuiltCv(Field(form, "builtCv")) is { } built && (await cvValidator.ValidateAsync(built, ct)).IsValid)
            {
                builtCvJson = JsonSerializer.Serialize(built, Json.Options);
                cvLine = BuilderSummary(built);
            }
            else errors["cv"] = BadBuiltCv;
        }
        else
        {
            file = form.Files.GetFile("cv");
            if (file is null || file.Length == 0) errors["cv"] = "Please attach your CV.";
            else if (file.Length > CredentialsEndpoints.MaxFileBytes) throw ApiException.TooLarge(TooLarge);
            else if (await SniffAsync(file, ct) is { } type) fileType = type;
            else errors["cv"] = WrongType;
        }
        if (errors.Count > 0) throw ApiException.Validation(errors);

        var job = await FindJobAsync(db, input.JobId!, ct) ?? throw new ApiException(404, JobGone);
        // The job was found by parsing the id, so store the canonical form, not whatever spelling was typed.
        var jobId = Guid.Parse(input.JobId!).ToString();

        var id = Guid.NewGuid();
        var name = input.Name!.Trim();
        string? cvKey = null;
        byte[]? attachment = null;
        if (file is not null)
        {
            cvKey = $"cv/{id}";
            await using var content = file.OpenReadStream();
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, ct);
            attachment = buffer.ToArray();
            buffer.Position = 0;
            await storage.PutAsync(cvKey, buffer, fileType!, ct);
            var sentAs = SafeName(file.FileName);
            cvLine = $"Attached: {AttachmentName(name, fileType!)}{(sentAs.Length > 0 ? $" (uploaded as \"{sentAs}\")" : "")}";
        }

        db.Applications.Add(new ApplicationEntity
        {
            Id = id,
            JobId = jobId,
            Name = name,
            Email = input.Email!,
            Phone = input.Phone!.Trim(),
            CoverNote = input.CoverNote?.Trim() ?? "",
            CvKey = cvKey,
            BuiltCv = builtCvJson,
            CreatedAt = time.GetUtcNow(),
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            if (cvKey is not null) await DeleteQuietlyAsync(storage, cvKey, log);
            throw;
        }

        var mail = MailTemplates.TeamNotification(
            $"Application: {job.Title} from {name}",
            [("Role", $"{job.Title}, {job.Company} ({job.Location})"), ("Name", name), ("Email", input.Email), ("Phone", input.Phone!.Trim()),
             ("Cover note", Trim(input.CoverNote)), ("CV", cvLine)],
            input.Email);
        // The attachment is named by us from what the bytes are, never by the uploader: "cv.pdf.exe" or "invoice.pdf" cannot reach staff.
        if (attachment is not null) mail = mail with { Attachments = [new MailAttachment(AttachmentName(name, fileType!), attachment)] };
        // The application is already saved and staff can read it under /admin, so a lost email is logged, not shown to the applicant.
        await submitter.SendToTeamAsync(mail, $"application {id}", ct);
        return Envelope.Ok(new { message = ApplicationSent });
    }

    private sealed record JobSummary(string Title, string Company, string Location);

    /// <summary>The open posted opening an application is for, or null when the id is not one.</summary>
    private static async Task<JobSummary?> FindJobAsync(AppDbContext db, string jobId, CancellationToken ct)
    {
        if (!Guid.TryParse(jobId, out var id)) return null;
        var row = await (from o in db.Openings.AsNoTracking()
                         where o.Id == id && o.Status == OpeningStatus.Open && o.Origin == Origin.Posted
                         join e in db.Employers.AsNoTracking() on o.EmployerId equals e.Id
                         select new { o.Title, Company = e.Name, o.Location }).FirstOrDefaultAsync(ct);
        return row is null ? null : new JobSummary(row.Title, row.Company, JsonSerializer.Serialize(row.Location, Json.Options).Trim('"'));
    }

    internal static async Task<IFormCollection> ReadFormAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength > CredentialsEndpoints.FormLimit) throw ApiException.TooLarge(TooLarge);
        if (!request.HasFormContentType) throw ApiException.BadRequest("We could not read that request.");
        try
        {
            return await request.ReadFormAsync(ct);
        }
        catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge })
        {
            throw ApiException.TooLarge(TooLarge);
        }
    }

    internal static string? Field(IFormCollection form, string key) => form.TryGetValue(key, out var v) ? v.ToString() : null;

    internal static BuiltCvInput? ReadBuiltCv(string? json)
    {
        try
        {
            return string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<BuiltCvInput>(json, Json.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The CV line in the team email, as <c>route.ts</c> wrote it.</summary>
    private static string BuilderSummary(BuiltCvInput cv)
    {
        var roles = cv.Experience!.Where(x => !string.IsNullOrWhiteSpace(x.Role))
            .Select(x => $"{x.Role!.Trim()}{(string.IsNullOrWhiteSpace(x.Company) ? "" : $" at {x.Company.Trim()}")}").ToList();
        return $"Built with the CV builder. {cv.Headline?.Trim()}{(roles.Count > 0 ? $" Experience: {string.Join("; ", roles)}." : "")}".Trim();
    }

    /// <summary>The CV's real type, PDF or a Word document without macros; null for anything else.</summary>
    internal static async Task<string?> SniffAsync(IFormFile file, CancellationToken ct)
    {
        var head = new byte[FileSniffer.HeadLength];
        int read;
        await using (var s = file.OpenReadStream())
            read = await s.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, ct);
        var type = FileSniffer.Detect(head.AsSpan(0, read));
        if (type == FileSniffer.Pdf) return type;
        if (type != FileSniffer.Docx) return null;
        await using var whole = file.OpenReadStream();
        using var copy = new MemoryStream();
        await whole.CopyToAsync(copy, ct);
        copy.Position = 0;
        return DocxCheck.IsPlainWordDocument(copy) ? type : null;
    }

    /// <summary>The uploader's file name, shown to the team as text only: no folders, no control characters, bounded.</summary>
    internal static string SafeName(string? clientName)
    {
        var name = Path.GetFileName((clientName ?? "").Replace('\\', '/'));
        name = new string([.. name.Where(c => !char.IsControl(c))]).Trim();
        return name.Length > MaxFileNameLength ? name[^MaxFileNameLength..] : name;
    }

    /// <summary>"cv-ada-lovelace.pdf": the applicant's name in plain letters and the extension of what the file really is.</summary>
    public static string AttachmentName(string applicant, string type)
    {
        var slug = string.Join('-', new string([.. applicant.Normalize(System.Text.NormalizationForm.FormD)
                .Where(c => char.IsAsciiLetterOrDigit(c) || char.IsWhiteSpace(c) || c == '-')])
            .ToLowerInvariant().Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries));
        if (slug.Length > 60) slug = slug[..60].TrimEnd('-');
        return $"cv{(slug.Length > 0 ? $"-{slug}" : "")}{(type == FileSniffer.Pdf ? ".pdf" : ".docx")}";
    }

    private static async Task DeleteQuietlyAsync(IStorage storage, string key, ILogger log)
    {
        try
        {
            await storage.DeleteAsync(key, CancellationToken.None);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Could not delete a stored CV after a failed save; it is orphaned");
        }
    }

    // ---- staff ----

    private static async Task<IResult> ListSubmissionsAsync(string? kind, AppDbContext db, CancellationToken ct)
    {
        if (kind is not null && !Kinds.Contains(kind))
            throw ApiException.Validation(new Dictionary<string, string> { ["kind"] = $"Choose one of: {string.Join(", ", Kinds)}." });

        var query = db.Submissions.AsNoTracking();
        if (kind is not null) query = query.Where(s => s.Kind == kind);
        var rows = await query.OrderByDescending(s => s.CreatedAt).ThenBy(s => s.Id).Take(ListLimit).ToListAsync(ct);
        return Envelope.Ok(new { submissions = rows.Select(s => new SubmissionView(s.Id, s.Kind, JsonNode.Parse(s.Payload), s.EmailSent, s.CreatedAt)).ToList() });
    }

    private static async Task<IResult> ListApplicationsAsync(AppDbContext db, CancellationToken ct)
    {
        var rows = await db.Applications.AsNoTracking().OrderByDescending(a => a.CreatedAt).ThenBy(a => a.Id).Take(ListLimit).ToListAsync(ct);
        return Envelope.Ok(new
        {
            applications = rows.Select(a => new ApplicationView(
                a.Id, a.JobId, a.Name, a.Email, a.Phone, a.CoverNote, a.CvKey is not null,
                a.BuiltCv is null ? null : JsonNode.Parse(a.BuiltCv), a.CreatedAt)).ToList(),
        });
    }

    /// <summary>A short-lived link to an applicant's CV. The audit row is saved before the link is made, so no link exists without a record of who asked.</summary>
    private static async Task<IResult> CvLinkAsync(Guid id, CurrentUser user, AppDbContext db, IStorage storage, TimeProvider time, CancellationToken ct)
    {
        var key = await db.Applications.AsNoTracking().Where(a => a.Id == id).Select(a => a.CvKey).FirstOrDefaultAsync(ct)
            ?? throw ApiException.NotFound();

        db.Record(time, user.ClerkId, "cv.read", id.ToString());
        await db.SaveChangesAsync(ct);
        return Envelope.Ok(new { url = await storage.SignedGetUrlAsync(key, CvLinkLifetime, ct) });
    }
}
