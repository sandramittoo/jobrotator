using System.Buffers.Text;
using System.Security.Cryptography;
using JobRotator.Api.Auth;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using JobRotator.Api.Http;
using JobRotator.Api.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace JobRotator.Api.Endpoints;

/// <summary>
/// What makes a member trusted: the agreement they sign after joining, the phone number Clerk confirms by text
/// (one per person), and the QR card an employer or staff member can scan to check both.
/// </summary>
public static class TrustEndpoints
{
    public const string PhoneIndex = "ix_members_phone_e164";
    private const int UserAgentMax = 300;

    public static void MapTrust(this RouteGroupBuilder v1)
    {
        // The agreement is public, so anyone can read it before joining, and every version stays readable.
        v1.MapGet("/agreement", CurrentAsync);
        v1.MapGet("/agreements/{version:int}", VersionAsync);
        v1.MapGet("/cards/{token}", CardAsync).RequireRateLimiting(RateLimiting.PublicReads);

        var me = v1.MapGroup("/me/member").RequireAuthorization(Policies.Member).RequireRateLimiting(RateLimiting.UserWrites);
        me.MapPost("/agreement", SignAsync).Validate<SignAgreementInput>();
        me.MapPost("/phone", ConfirmPhoneAsync).Validate<ConfirmPhoneInput>();
        me.MapGet("/card", MyCardAsync);
        me.MapPost("/card/reset", ResetCardAsync);

        v1.MapPost("/admin/agreement", PublishAsync).RequireAuthorization(Policies.Admin).Validate<PublishAgreementInput>();
    }

    private static async Task<IResult> CurrentAsync(AppDbContext db, CancellationToken ct) =>
        Envelope.Ok(new { agreement = Mapping.ToDomain(await LatestAsync(db, ct)) });

    private static async Task<IResult> VersionAsync(int version, AppDbContext db, CancellationToken ct)
    {
        var row = await db.Agreements.AsNoTracking().FirstOrDefaultAsync(a => a.Version == version, ct) ?? throw ApiException.NotFound();
        return Envelope.Ok(new { agreement = Mapping.ToDomain(row) });
    }

    private static async Task<IResult> SignAsync(
        SignAgreementInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier,
        HttpContext http, TimeProvider time, ILogger<RotationEngine> log, CancellationToken ct)
    {
        var id = await user.MemberIdAsync();
        var current = await LatestAsync(db, ct);
        if (input.Version != current.Version)
            throw ApiException.Conflict("The agreement was updated while you were reading it. Please read the new version and sign again.");

        var row = await db.Members.FirstOrDefaultAsync(m => m.Id == id, ct) ?? throw ApiException.NotFound();
        if (NameKey(input.SignedName) != NameKey(row.Name))
            throw ApiException.Validation(
                new Dictionary<string, string> { ["signedName"] = $"Type your full name as it appears on your profile: {row.Name}." },
                "Your signature must match the name on your profile.");

        var agent = http.Request.Headers.UserAgent.ToString();
        var signature = new AgreementSignatureEntity
        {
            Id = Guid.NewGuid(),
            MemberId = id,
            Version = current.Version,
            SignedName = Clean(input.SignedName),
            SignedAt = time.GetUtcNow(),
            Ip = http.Connection.RemoteIpAddress?.ToString(),
            UserAgent = agent.Length > UserAgentMax ? agent[..UserAgentMax] : agent,
        };
        db.AgreementSignatures.Add(signature);
        row.AgreementVersion = signature.Version;
        row.AgreementName = signature.SignedName;
        row.AgreementSignedAt = signature.SignedAt;
        row.AgreementIp = signature.Ip;
        row.AgreementUserAgent = signature.UserAgent;
        db.Record(time, user.ClerkId, "member.agreement.signed", $"{id}:v{current.Version}");
        await db.SaveChangesAsync(ct);

        // Signing can make the member eligible for lines they were left out of.
        await MembersEndpoints.RerunAndNotifyAsync(engine, notifier, log, ct);
        return Envelope.Ok(new { member = await MembersEndpoints.LoadAsync(db, id, ct) });
    }

    private static async Task<IResult> ConfirmPhoneAsync(
        ConfirmPhoneInput input, CurrentUser user, AppDbContext db, IClerkClient clerk, RotationEngine engine,
        OfferNotifier notifier, TimeProvider time, ILogger<RotationEngine> log, CancellationToken ct)
    {
        var id = await user.MemberIdAsync();
        var e164 = PhoneNumbers.ToE164(input.Phone) ?? throw ApiException.BadRequest("Enter a phone number with its area code.");

        // The browser does the texting with Clerk; the API only believes Clerk.
        ClerkContact? contact;
        try
        {
            contact = await clerk.GetContactAsync(user.ClerkId, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Could not read a member's verified phone numbers from Clerk");
            throw ApiException.Upstream("We could not check your phone number just now. Please try again.");
        }
        if (contact is null || !contact.VerifiedPhones.Contains(e164))
            throw ApiException.Conflict("That number is not confirmed yet. Enter the code we texted you, then try again.");

        var row = await db.Members.FirstOrDefaultAsync(m => m.Id == id, ct) ?? throw ApiException.NotFound();
        if (row.PhoneE164 == e164 && row.PhoneVerifiedAt is not null)
            return Envelope.Ok(new { member = await MembersEndpoints.LoadAsync(db, id, ct) });

        row.Phone = input.Phone.Trim();
        row.PhoneE164 = e164;
        row.PhoneVerifiedAt = time.GetUtcNow();
        db.Record(time, user.ClerkId, "member.phone.confirmed", id.ToString());
        await SavePhoneAsync(db, ct);

        await MembersEndpoints.RerunAndNotifyAsync(engine, notifier, log, ct);
        return Envelope.Ok(new { member = await MembersEndpoints.LoadAsync(db, id, ct) });
    }

    /// <summary>Saves a confirmed number; the unique index turns a second account with the same number into a clear 409.</summary>
    internal static async Task SavePhoneAsync(AppDbContext db, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: PhoneIndex })
        {
            throw DuplicatePhone();
        }
    }

    internal static ApiException DuplicatePhone() => ApiException.Conflict(
        "That phone number is already on another Job Rotator account. Each person can have one account: sign in to that one, or contact us if this is a mistake.");

    private static async Task<IResult> MyCardAsync(CurrentUser user, AppDbContext db, CancellationToken ct)
    {
        var id = await user.MemberIdAsync();
        var row = await db.Members.FirstOrDefaultAsync(m => m.Id == id, ct) ?? throw ApiException.NotFound();
        if (row.CardToken is null)
        {
            row.CardToken = NewToken();
            await db.SaveChangesAsync(ct);
        }
        return Envelope.Ok(new { token = row.CardToken });
    }

    private static async Task<IResult> ResetCardAsync(CurrentUser user, AppDbContext db, TimeProvider time, CancellationToken ct)
    {
        var id = await user.MemberIdAsync();
        var row = await db.Members.FirstOrDefaultAsync(m => m.Id == id, ct) ?? throw ApiException.NotFound();
        row.CardToken = NewToken();
        db.Record(time, user.ClerkId, "member.card.reset", id.ToString());
        await db.SaveChangesAsync(ct);
        return Envelope.Ok(new { token = row.CardToken });
    }

    /// <summary>
    /// What the QR code opens. Shown to whoever holds the link, so it carries only what a member would show by handing
    /// over the card: first name and last initial, the agreement and phone checks, and certificates staff have verified.
    /// Never contact details, location, groups or private details.
    /// </summary>
    private static async Task<IResult> CardAsync(string token, AppDbContext db, CancellationToken ct)
    {
        if (token.Length != 22 || !token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) throw ApiException.NotFound();
        var row = await db.Members.AsNoTracking().Where(m => m.CardToken == token)
            .Include(m => m.Credentials).Include(m => m.Placements).AsSplitQuery()
            .FirstOrDefaultAsync(ct) ?? throw ApiException.NotFound();

        var card = new MemberCard(
            ShortName(row.Name),
            row.Joined,
            row.Status,
            row.AgreementSignedAt,
            row.AgreementVersion,
            row.PhoneVerifiedAt is not null,
            [.. row.Credentials.Where(c => c.Verified).OrderBy(c => c.Name).Select(c => new CardCredential(c.Name, c.Issuer, c.Expires))],
            row.Placements.Count,
            row.Placements.Count(p => p.Reference));
        return Envelope.Ok(new { card });
    }

    private static async Task<IResult> PublishAsync(
        PublishAgreementInput input, CurrentUser user, AppDbContext db, RotationEngine engine, OfferNotifier notifier,
        TimeProvider time, ILogger<RotationEngine> log, CancellationToken ct)
    {
        var latest = await LatestAsync(db, ct);
        var row = new AgreementEntity
        {
            Version = latest.Version + 1,
            Title = input.Title.Trim(),
            Body = input.Body.Trim(),
            PublishedAt = time.GetUtcNow(),
            PublishedBy = user.ClerkId,
        };
        db.Agreements.Add(row);
        db.Record(time, user.ClerkId, "agreement.published", input.EveryoneSignsAgain ? $"v{row.Version}, everyone signs again" : $"v{row.Version}");
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                throw ApiException.Conflict("Someone published a new version at the same moment. Reload and try again.");
            }
            // The signatures themselves stay in agreement_signatures; only "signed the one that counts" is cleared.
            if (input.EveryoneSignsAgain)
                await db.Members.Where(m => m.AgreementVersion != null).ExecuteUpdateAsync(s => s
                    .SetProperty(m => m.AgreementVersion, (int?)null)
                    .SetProperty(m => m.AgreementName, (string?)null)
                    .SetProperty(m => m.AgreementSignedAt, (DateTimeOffset?)null)
                    .SetProperty(m => m.AgreementIp, (string?)null)
                    .SetProperty(m => m.AgreementUserAgent, (string?)null), ct);
            await tx.CommitAsync(ct);
        }

        // Nobody unsigned is offered work, so outstanding offers pass on (and lines wait) until people sign.
        if (input.EveryoneSignsAgain) await MembersEndpoints.RerunAndNotifyAsync(engine, notifier, log, ct);
        return Envelope.Created(new { agreement = Mapping.ToDomain(row) });
    }

    private static async Task<AgreementEntity> LatestAsync(AppDbContext db, CancellationToken ct) =>
        await db.Agreements.AsNoTracking().OrderByDescending(a => a.Version).FirstOrDefaultAsync(ct)
            ?? throw ApiException.Conflict("There is no member agreement yet.");

    /// <summary>128 random bits, URL-safe: 22 characters nobody can guess.</summary>
    private static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));

    private static string Clean(string name) => string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string NameKey(string name) => Clean(name).ToLowerInvariant();

    /// <summary>"Ada Lovelace" becomes "Ada L."; a single name stays as it is.</summary>
    internal static string ShortName(string name)
    {
        var parts = Clean(name).Split(' ');
        return parts.Length == 1 ? parts[0] : $"{parts[0]} {char.ToUpperInvariant(parts[^1][0])}.";
    }
}
