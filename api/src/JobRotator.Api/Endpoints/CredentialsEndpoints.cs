using System.Text.RegularExpressions;
using FluentValidation;
using JobRotator.Api.Auth;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using JobRotator.Api.Http;
using JobRotator.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace JobRotator.Api.Endpoints;

public record CredentialInput(CredentialKind Kind, string Name, string Issuer, string Year, DateOnly? Expires);

public sealed partial class CredentialValidator : AbstractValidator<CredentialInput>
{
    [GeneratedRegex(@"^\d{4}$")]
    private static partial Regex YearPattern();

    public CredentialValidator()
    {
        RuleFor(x => x.Kind).IsInEnum().WithMessage("Choose degree, diploma, certificate or licence.");
        RuleFor(x => x.Name).Must(v => v is not null && v.Trim().Length is >= 2 and <= 100).WithMessage("Enter the name of the credential, between 2 and 100 characters.");
        // Both are optional on the site, which sends them blank: a common certificate is added with one tap.
        RuleFor(x => x.Issuer).Must(v => v is not null && v.Trim().Length <= 100).WithMessage("Say who issued it, in 100 characters or fewer.");
        RuleFor(x => x.Year).Must(v => v is not null && (v.Length == 0 || YearPattern().IsMatch(v))).WithMessage("Enter a four digit year.");
    }
}

/// <summary>Members keep a list of credentials and attach one proof file to each. Staff verify them; a new proof always starts unverified.</summary>
public static class CredentialsEndpoints
{
    public const long MaxFileBytes = 5 * 1024 * 1024;
    private const long EnvelopeSlack = 64 * 1024;

    /// <summary>The ceiling the form reader enforces: the file limit plus the multipart framing and any text fields.</summary>
    public const long FormLimit = MaxFileBytes + EnvelopeSlack;

    private const string TooLarge = "Files must be 5 MB or smaller.";
    private const string WrongType = "Proof must be a PDF, JPEG or PNG.";
    private const int MaxNameLength = 120;
    /// <summary>More than anyone holds, and a ceiling on how much one account can add.</summary>
    public const int MaxPerMember = 20;

    public static void MapCredentials(this RouteGroupBuilder v1)
    {
        var g = v1.MapGroup("/me/credentials").RequireAuthorization(Policies.Member).RequireRateLimiting(RateLimiting.UserWrites);
        g.MapPost("", AddAsync).Validate<CredentialInput>();
        g.MapPatch("{id:guid}", EditAsync).Validate<CredentialInput>();
        g.MapDelete("{id:guid}", DeleteAsync);
        // Token-authenticated API with no cookies, so there is nothing for a forged form post to ride on.
        g.MapPost("{id:guid}/proof", UploadProofAsync).DisableAntiforgery();
    }

    private static async Task<IResult> AddAsync(CredentialInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier, ILogger<RotationEngine> log, CancellationToken ct)
    {
        var memberId = await user.MemberIdAsync();
        if (await db.Credentials.CountAsync(c => c.MemberId == memberId, ct) >= MaxPerMember)
            throw ApiException.Conflict($"You can list up to {MaxPerMember} certificates and degrees. Remove one to add another.");
        var row = new CredentialEntity
        {
            Id = Guid.NewGuid(),
            MemberId = memberId,
            Kind = input.Kind,
            Name = input.Name.Trim(),
            Issuer = input.Issuer.Trim(),
            Year = input.Year,
            Expires = input.Expires,
        };
        db.Credentials.Add(row);
        await db.SaveChangesAsync(ct);

        // A held certificate can open lines that required it.
        await RerunAndNotifyAsync(engine, notifier, log, ct);
        return Envelope.Created(new { credential = Mapping.ToDomain(row) });
    }

    /// <summary>Changes a credential's details and keeps its proof file. Like a new proof, any edit sends it back to unchecked.</summary>
    private static async Task<IResult> EditAsync(Guid id, CredentialInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier, ILogger<RotationEngine> log, CancellationToken ct)
    {
        var memberId = await user.MemberIdAsync();
        var row = await db.Credentials.FirstOrDefaultAsync(c => c.Id == id && c.MemberId == memberId, ct) ?? throw ApiException.NotFound();
        row.Kind = input.Kind;
        row.Name = input.Name.Trim();
        row.Issuer = input.Issuer.Trim();
        row.Year = input.Year;
        if (row.Expires != input.Expires) row.ExpiryRemindedAt = null;
        row.Expires = input.Expires;
        row.Verified = false;
        await db.SaveChangesAsync(ct);

        // An unchecked certificate can take a member out of lines that required it.
        await RerunAndNotifyAsync(engine, notifier, log, ct);
        return Envelope.Ok(new { credential = Mapping.ToDomain(row) });
    }

    private static async Task<IResult> DeleteAsync(Guid id, CurrentUser user, AppDbContext db, IStorage storage, RotationEngine engine, OfferNotifier notifier, ILogger<RotationEngine> log, CancellationToken ct)
    {
        var memberId = await user.MemberIdAsync();
        var row = await db.Credentials.FirstOrDefaultAsync(c => c.Id == id && c.MemberId == memberId, ct) ?? throw ApiException.NotFound();
        var key = row.ProofKey;

        db.Credentials.Remove(row);
        await db.SaveChangesAsync(ct);

        await DeleteFileQuietlyAsync(storage, key, log);
        await RerunAndNotifyAsync(engine, notifier, log, ct);
        return Envelope.Ok();
    }

    private static async Task<IResult> UploadProofAsync(
        Guid id, HttpRequest request, CurrentUser user, AppDbContext db, IStorage storage, TimeProvider time,
        RotationEngine engine, OfferNotifier notifier, ILogger<RotationEngine> log, CancellationToken ct)
    {
        var memberId = await user.MemberIdAsync();
        // Ownership first: someone else's credential id is a 404 whatever they send.
        var row = await db.Credentials.FirstOrDefaultAsync(c => c.Id == id && c.MemberId == memberId, ct) ?? throw ApiException.NotFound();

        var file = await ReadFileAsync(request, ct);
        var type = await SniffAsync(file, ct);

        // The key comes from ids and a fresh guid, never from anything the client named.
        var newKey = $"proof/{memberId}/{id}/{Guid.NewGuid():N}";
        await using (var content = file.OpenReadStream())
            await storage.PutAsync(newKey, content, type, ct);

        var oldKey = row.ProofKey;
        row.ProofKey = newKey;
        row.ProofName = SafeName(file.FileName, type);
        row.ProofType = type;
        row.ProofSize = file.Length;
        row.UploadedAt = time.GetUtcNow();
        row.RejectedReason = null;
        row.Verified = false;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await DeleteFileQuietlyAsync(storage, newKey, log);
            throw;
        }

        if (oldKey is not null) await DeleteFileQuietlyAsync(storage, oldKey, log);
        // Losing a verified certificate can take a member out of lines that required it.
        await RerunAndNotifyAsync(engine, notifier, log, ct);
        return Envelope.Ok(new { credential = Mapping.ToDomain(row) });
    }

    private static async Task<IFormFile> ReadFileAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength > FormLimit) throw ApiException.TooLarge(TooLarge);
        if (!request.HasFormContentType) throw NoFile();

        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(ct);
        }
        catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge })
        {
            throw ApiException.TooLarge(TooLarge);
        }

        var file = form.Files.GetFile("file");
        if (file is null || file.Length == 0) throw NoFile();
        if (file.Length > MaxFileBytes) throw ApiException.TooLarge(TooLarge);
        return file;
    }

    private static async Task<string> SniffAsync(IFormFile file, CancellationToken ct)
    {
        var head = new byte[FileSniffer.HeadLength];
        int read;
        await using (var s = file.OpenReadStream())
            read = await s.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, ct);

        var type = FileSniffer.Detect(head.AsSpan(0, read));
        // DOCX is allowed for CVs, not for credential proof.
        if (type is not (FileSniffer.Pdf or FileSniffer.Jpeg or FileSniffer.Png))
            throw ApiException.Validation(new Dictionary<string, string> { ["file"] = WrongType }, WrongType);
        return type;
    }

    private static ApiException NoFile() =>
        ApiException.Validation(new Dictionary<string, string> { ["file"] = "Choose a file to upload." }, "Choose a file to upload.");

    /// <summary>The name shown back to the member: no folders, no control characters, bounded length. It is never used to build a storage key.</summary>
    private static string SafeName(string? clientName, string type)
    {
        var name = Path.GetFileName((clientName ?? "").Replace('\\', '/'));
        name = new string([.. name.Where(c => !char.IsControl(c))]).Trim();
        if (name.Length > MaxNameLength) name = name[^MaxNameLength..];
        if (name.Length > 0) return name;
        return type switch { FileSniffer.Pdf => "proof.pdf", FileSniffer.Png => "proof.png", _ => "proof.jpg" };
    }

    private static async Task DeleteFileQuietlyAsync(IStorage storage, string? key, ILogger log)
    {
        if (key is null) return;
        try
        {
            await storage.DeleteAsync(key, CancellationToken.None);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Could not delete a stored proof file; it is orphaned");
        }
    }

    /// <summary>Same contract as the member endpoints: a failure after the change is saved is logged, and the worker's next run repeats the re-run.</summary>
    private static async Task RerunAndNotifyAsync(RotationEngine engine, OfferNotifier notifier, ILogger log, CancellationToken ct)
    {
        try
        {
            await notifier.SendAsync(await engine.RerunAsync(ct), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Re-running the lines after a credential change failed; the worker will pick it up");
        }
    }
}
