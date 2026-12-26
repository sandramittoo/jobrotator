using System.Text.Json;
using System.Text.Json.Nodes;
using FluentValidation;
using JobRotator.Api.Auth;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using JobRotator.Api.Http;
using JobRotator.Api.Rotation;
using JobRotator.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace JobRotator.Api.Endpoints;

/// <summary>
/// Choosing a rotation group, and the resumes that help a company choose. Members keep one resume on their profile;
/// a company opens it from a line that person is in, under the rule in <see cref="Queue.ResumeShown"/>, and reads the
/// applications its openings get from the job board. Files only ever leave through five-minute links, and each read is recorded.
/// </summary>
public static class CandidatesEndpoints
{
    private static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(5);
    private const string BuiltName = "Made with the CV builder";
    private const int MaxApplicants = 200;

    public static void MapCandidates(this RouteGroupBuilder v1)
    {
        var member = v1.MapGroup("/me/member/resume").RequireAuthorization(Policies.Member).RequireRateLimiting(RateLimiting.UserWrites);
        // Token-authenticated API with no cookies, so there is nothing for a forged form post to ride on.
        member.MapPost("", SaveResumeAsync).DisableAntiforgery();
        member.MapGet("", OwnResumeAsync);
        member.MapDelete("", DeleteResumeAsync);

        var employer = v1.MapGroup("/me/openings/{id:guid}").RequireAuthorization(Policies.Employer).RequireRateLimiting(RateLimiting.UserWrites);
        employer.MapPost("/candidates/{memberId:guid}", DecideAsync).Validate<DecisionInput>();
        employer.MapGet("/candidates/{memberId:guid}/resume", CandidateResumeAsync);
        employer.MapGet("/applications", ApplicantsAsync);
        employer.MapGet("/applications/{applicationId:guid}/cv", ApplicantCvAsync);

        var admin = v1.MapGroup("/admin").RequireAuthorization(Policies.Admin);
        admin.MapPost("/openings/{id:guid}/candidates/{memberId:guid}", DecideAsAdminAsync).Validate<DecisionInput>();
        admin.MapGet("/members/{id:guid}/resume", MemberResumeAsync);
    }

    // ---- the member's own resume ----

    /// <summary>Saves the member's resume, replacing the last one: a PDF or Word file, or the CV they made in the builder.</summary>
    private static async Task<IResult> SaveResumeAsync(
        HttpRequest request, CurrentUser user, AppDbContext db, IStorage storage, IValidator<BuiltCvInput> cvValidator, TimeProvider time,
        ILogger<RotationEngine> log, CancellationToken ct)
    {
        var memberId = await user.MemberIdAsync();
        var row = await db.Members.FirstOrDefaultAsync(m => m.Id == memberId, ct) ?? throw ApiException.NotFound();
        var form = await FormsEndpoints.ReadFormAsync(request, ct);
        var oldKey = row.ResumeKey;

        if (FormsEndpoints.Field(form, "cvSource") == "builder")
        {
            if (FormsEndpoints.ReadBuiltCv(FormsEndpoints.Field(form, "builtCv")) is not { } built || !(await cvValidator.ValidateAsync(built, ct)).IsValid)
                throw Refuse(FormsEndpoints.BadBuiltCv);
            (row.ResumeKey, row.ResumeName, row.ResumeSize) = (null, BuiltName, null);
            row.BuiltResume = JsonSerializer.Serialize(built, Json.Options);
        }
        else
        {
            var file = form.Files.GetFile("file");
            if (file is null || file.Length == 0) throw Refuse("Choose a file to upload.");
            if (file.Length > CredentialsEndpoints.MaxFileBytes) throw ApiException.TooLarge(FormsEndpoints.TooLarge);
            var type = await FormsEndpoints.SniffAsync(file, ct) ?? throw Refuse(FormsEndpoints.WrongType);
            // The key comes from ids and a fresh guid, never from anything the client named.
            var key = $"resume/{memberId}/{Guid.NewGuid():N}";
            await using (var content = file.OpenReadStream()) await storage.PutAsync(key, content, type, ct);
            var name = FormsEndpoints.SafeName(file.FileName);
            (row.ResumeKey, row.ResumeName, row.ResumeSize) = (key, name.Length > 0 ? name : type == FileSniffer.Pdf ? "resume.pdf" : "resume.docx", file.Length);
            row.BuiltResume = null;
        }
        row.ResumeUploadedAt = time.GetUtcNow();
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            if (row.ResumeKey is { } stored && stored != oldKey) await DeleteQuietlyAsync(storage, stored, log);
            throw;
        }
        if (oldKey is not null) await DeleteQuietlyAsync(storage, oldKey, log);
        return Envelope.Ok(new { resume = new ResumeMeta(row.ResumeName!, row.ResumeSize ?? 0, row.BuiltResume is not null, row.ResumeUploadedAt.Value) });
    }

    private static async Task<IResult> OwnResumeAsync(CurrentUser user, AppDbContext db, IStorage storage, CancellationToken ct) =>
        await OpenAsync(db, storage, await user.MemberIdAsync(), ct);

    private static async Task<IResult> DeleteResumeAsync(CurrentUser user, AppDbContext db, IStorage storage, ILogger<RotationEngine> log, CancellationToken ct)
    {
        var memberId = await user.MemberIdAsync();
        var row = await db.Members.FirstOrDefaultAsync(m => m.Id == memberId, ct) ?? throw ApiException.NotFound();
        var key = row.ResumeKey;
        (row.ResumeKey, row.ResumeName, row.ResumeSize, row.BuiltResume, row.ResumeUploadedAt) = (null, null, null, null, null);
        await db.SaveChangesAsync(ct);
        if (key is not null) await DeleteQuietlyAsync(storage, key, log);
        return Envelope.Ok();
    }

    // ---- the company ----

    private static async Task<IResult> DecideAsync(
        Guid id, Guid memberId, DecisionInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier,
        TimeProvider time, ILogger<RotationEngine> log, CancellationToken ct) =>
        await SaveDecisionAsync(id, await user.EmployerIdAsync(), memberId, input, user, db, engine, notifier, time, log, ct);

    /// <summary>Staff choosing for a company, such as one with no sign-in of its own.</summary>
    private static async Task<IResult> DecideAsAdminAsync(
        Guid id, Guid memberId, DecisionInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier,
        TimeProvider time, ILogger<RotationEngine> log, CancellationToken ct) =>
        await SaveDecisionAsync(id, null, memberId, input, user, db, engine, notifier, time, log, ct);

    private static async Task<IResult> SaveDecisionAsync(
        Guid id, Guid? employerId, Guid memberId, DecisionInput input, CurrentUser user, AppDbContext db, RotationEngine engine,
        OfferNotifier notifier, TimeProvider time, ILogger<RotationEngine> log, CancellationToken ct)
    {
        var accept = input.Accept!.Value;
        IReadOnlyList<OfferEvent> offers;
        try
        {
            offers = await engine.DecideAsync(id, employerId, memberId, accept, input.Reason?.Trim(), ct);
        }
        catch (EngineException e) when (e.Error == EngineError.NotFound)
        {
            throw ApiException.NotFound();
        }
        catch (EngineException e) when (e.Error == EngineError.NothingToDecide)
        {
            throw ApiException.Conflict("Only an open rotation role has a group to choose. Other openings are offered down the line in order.");
        }
        catch (EngineException e) when (e.Error == EngineError.AlreadyAnswered)
        {
            throw ApiException.Conflict("They have a stint booked. You can take them out of the group once it is over.");
        }
        await notifier.SendAsync(offers, ct);
        await AdminEndpoints.RecordAfterCommitAsync(db, time, log, user.ClerkId, accept ? "candidate.accept" : "candidate.decline", $"{id}:{memberId}", ct);
        return Envelope.Ok(await RotationEndpoints.WrapAsync(db, id, ct));
    }

    /// <summary>The resume of someone in one of the company's lines. The same 404 whether the opening, the person or the resume is missing, or it is not theirs to see.</summary>
    private static async Task<IResult> CandidateResumeAsync(
        Guid id, Guid memberId, CurrentUser user, AppDbContext db, IStorage storage, TimeProvider time, CancellationToken ct)
    {
        var employerId = await user.EmployerIdAsync();
        var row = await db.Openings.AsNoTracking().Where(o => o.Id == id && o.EmployerId == employerId)
            .Include(o => o.QueueEntries).Include(o => o.Applications).AsSplitQuery().FirstOrDefaultAsync(ct) ?? throw ApiException.NotFound();
        var opening = Mapping.ToDomain(row);
        var entry = opening.Queue.FirstOrDefault(e => e.MemberId == memberId);
        if (entry is null || !Queue.ResumeShown(opening, entry)) throw ApiException.NotFound();

        // Saved before the link is made, so no link exists without a record of who asked.
        db.Record(time, user.ClerkId, "resume.read", $"{id}:{memberId}");
        return await OpenAsync(db, storage, memberId, ct);
    }

    /// <summary>Who applied to this opening from the job board, newest first. Each agreed on the form to share their details with this company.</summary>
    private static async Task<IResult> ApplicantsAsync(Guid id, CurrentUser user, AppDbContext db, CancellationToken ct)
    {
        await OwnOpeningAsync(id, user, db, ct);
        var jobId = id.ToString();
        var rows = await db.Applications.AsNoTracking().Where(a => a.JobId == jobId)
            .OrderByDescending(a => a.CreatedAt).ThenBy(a => a.Id).Take(MaxApplicants).ToListAsync(ct);
        return Envelope.Ok(new
        {
            applications = rows.Select(a => new JobBoardApplicant(
                a.Id, a.Name, a.Email, a.Phone, a.CoverNote, a.CvKey is not null, a.BuiltCv is null ? null : JsonNode.Parse(a.BuiltCv), a.CreatedAt)).ToList(),
        });
    }

    private static async Task<IResult> ApplicantCvAsync(
        Guid id, Guid applicationId, CurrentUser user, AppDbContext db, IStorage storage, TimeProvider time, CancellationToken ct)
    {
        await OwnOpeningAsync(id, user, db, ct);
        var jobId = id.ToString();
        var key = await db.Applications.AsNoTracking().Where(a => a.Id == applicationId && a.JobId == jobId).Select(a => a.CvKey).FirstOrDefaultAsync(ct)
            ?? throw ApiException.NotFound();
        db.Record(time, user.ClerkId, "cv.read", applicationId.ToString());
        await db.SaveChangesAsync(ct);
        return Envelope.Ok(new { url = await storage.SignedGetUrlAsync(key, LinkLifetime, ct) });
    }

    private static async Task OwnOpeningAsync(Guid id, CurrentUser user, AppDbContext db, CancellationToken ct)
    {
        var employerId = await user.EmployerIdAsync();
        if (!await db.Openings.AsNoTracking().AnyAsync(o => o.Id == id && o.EmployerId == employerId, ct)) throw ApiException.NotFound();
    }

    // ---- staff ----

    private static async Task<IResult> MemberResumeAsync(
        Guid id, CurrentUser user, AppDbContext db, IStorage storage, TimeProvider time, CancellationToken ct)
    {
        db.Record(time, user.ClerkId, "resume.read", id.ToString());
        return await OpenAsync(db, storage, id, ct);
    }

    // ---- shared ----

    internal static ResumeKind? KindOf(bool file, bool built) => file ? ResumeKind.File : built ? ResumeKind.Built : null;

    /// <summary>A five-minute link to the file, or the CV itself when it was made in the builder. Saves any audit row waiting on the context first.</summary>
    private static async Task<IResult> OpenAsync(AppDbContext db, IStorage storage, Guid memberId, CancellationToken ct)
    {
        var resume = await db.Members.AsNoTracking().Where(m => m.Id == memberId).Select(m => new { m.ResumeKey, m.BuiltResume }).FirstOrDefaultAsync(ct);
        if (resume is null || (resume.ResumeKey is null && resume.BuiltResume is null)) throw ApiException.NotFound();
        await db.SaveChangesAsync(ct);
        return Envelope.Ok(new
        {
            url = resume.ResumeKey is { } key ? await storage.SignedGetUrlAsync(key, LinkLifetime, ct) : null,
            builtCv = resume.BuiltResume is { } json ? JsonNode.Parse(json) : null,
        });
    }

    private static ApiException Refuse(string message) =>
        ApiException.Validation(new Dictionary<string, string> { ["file"] = message }, message);

    private static async Task DeleteQuietlyAsync(IStorage storage, string key, ILogger log)
    {
        try
        {
            await storage.DeleteAsync(key, CancellationToken.None);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Could not delete a stored resume; it is orphaned");
        }
    }
}
