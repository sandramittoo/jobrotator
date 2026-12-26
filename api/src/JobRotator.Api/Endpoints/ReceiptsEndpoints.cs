using JobRotator.Api.Auth;
using JobRotator.Api.Config;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Rotation;
using JobRotator.Api.Http;
using JobRotator.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace JobRotator.Api.Endpoints;

/// <summary>A payment the caller made, with a PDF receipt behind it.</summary>
/// <param name="ForName">The first name of whoever a buyout is for.</param>
public record ReceiptView(Guid Id, string Kind, string PlanId, string? ForName, long AmountCents, string Currency, DateTimeOffset CreatedAt);

/// <summary>What someone has paid Job Rotator, and a PDF invoice and receipt for each payment.</summary>
public static class ReceiptsEndpoints
{
    private const int ListLimit = 100;

    public static void MapReceipts(this RouteGroupBuilder v1)
    {
        v1.MapGet("/me/receipts", ListAsync).RequireAuthorization();
        v1.MapGet("/me/receipts/{id:guid}", MineAsync).RequireAuthorization();
        v1.MapGet("/admin/payments/{id:guid}/receipt", AdminAsync).RequireAuthorization(Policies.Admin);
        // For whoever comes back from paying, signed in or not: only they hold the session's id. It names nobody.
        v1.MapGet("/checkout/sessions/{sessionId}/receipt", SessionAsync).RequireRateLimiting(RateLimiting.PublicReads);
    }

    private static async Task<IResult> ListAsync(CurrentUser user, AppDbContext db, CancellationToken ct) =>
        Envelope.Ok(new { receipts = await ViewsAsync(db, await PaidByAsync(user, db), ct) });

    private static async Task<IResult> MineAsync(Guid id, CurrentUser user, AppDbContext db, IStripeGateway stripe, IOptions<AppOptions> options, CancellationToken ct) =>
        await SendAsync((await PaidByAsync(user, db)).Where(p => p.Id == id), named: true, db, stripe, options.Value, ct);

    private static Task<IResult> AdminAsync(Guid id, AppDbContext db, IStripeGateway stripe, IOptions<AppOptions> options, CancellationToken ct) =>
        SendAsync(Paid(db).Where(p => p.Id == id), named: true, db, stripe, options.Value, ct);

    private static Task<IResult> SessionAsync(string sessionId, AppDbContext db, IStripeGateway stripe, IOptions<AppOptions> options, CancellationToken ct) =>
        SendAsync(Paid(db).Where(p => p.StripeSessionId == sessionId && sessionId.StartsWith("cs_")), named: false, db, stripe, options.Value, ct);

    private static IQueryable<PaymentEntity> Paid(AppDbContext db) => db.Payments.AsNoTracking().Where(p => p.Status == "paid");

    /// <summary>What the caller paid for. A buyout carries the member's id too, but the company paid it, so it is not theirs to see here.</summary>
    private static async Task<IQueryable<PaymentEntity>> PaidByAsync(CurrentUser user, AppDbContext db)
    {
        switch (await user.RoleAsync())
        {
            case Role.Employer:
                var employerId = await user.EmployerIdAsync();
                return Paid(db).Where(p => p.EmployerId == employerId);
            case Role.Member:
                var memberId = await user.MemberIdAsync();
                return Paid(db).Where(p => p.MemberId == memberId && p.Kind == "membership");
            default:
                throw ApiException.Forbidden();
        }
    }

    internal static async Task<List<ReceiptView>> ViewsAsync(AppDbContext db, IQueryable<PaymentEntity> payments, CancellationToken ct)
    {
        var rows = await payments.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id).Take(ListLimit)
            .Select(p => new { p, For = p.Kind == "buyout" ? db.Members.Where(m => m.Id == p.MemberId).Select(m => m.Name).FirstOrDefault() : null }).ToListAsync(ct);
        return [.. rows.Select(r => new ReceiptView(
            r.p.Id, r.p.Kind, r.p.PlanId, r.For is null ? null : EmployersEndpoints.FirstName(r.For), r.p.AmountCents, r.p.Currency, r.p.CreatedAt))];
    }

    private static async Task<IResult> SendAsync(
        IQueryable<PaymentEntity> one, bool named, AppDbContext db, IStripeGateway stripe, AppOptions options, CancellationToken ct)
    {
        var p = await one.SingleOrDefaultAsync(ct) ?? throw ApiException.NotFound();
        var member = await db.Members.AsNoTracking().Where(m => m.Id == p.MemberId).Select(m => new { m.Name, m.Email }).FirstOrDefaultAsync(ct);
        var employer = await db.Employers.AsNoTracking().Where(e => e.Id == p.EmployerId).Select(e => new { e.Name, e.Contact, e.Email }).FirstOrDefaultAsync(ct);

        IReadOnlyList<string> billedTo = !named ? []
            : employer is not null ? [employer.Name, employer.Contact, employer.Email]
            : member is not null && p.Kind == "membership" ? [member.Name, member.Email]
            : [];
        var (item, detail) = p.Kind switch
        {
            "membership" => (Enum.TryParse<MembershipId>(p.PlanId, ignoreCase: true, out var plan) ? $"{PlanCatalog.MembershipName(plan)} membership" : "Membership",
                $"One month from {BusinessClock.Today(p.CreatedAt).ToString("MMMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture)}."),
            "advert" => (PlanCatalog.FindAdvert(p.PlanId)?.Name ?? "Advert", PlanCatalog.FindAdvert(p.PlanId)?.Blurb ?? ""),
            _ => (named && member is not null ? $"Contract buyout for {EmployersEndpoints.FirstName(member.Name)}" : "Contract buyout", "Startup money for their new job, passed on to them in full."),
        };
        // A renewal is recorded by its invoice, whose id does not say which mode it was in; a session's does.
        var test = p.StripeSessionId.StartsWith("cs_", StringComparison.Ordinal) ? p.StripeSessionId.StartsWith("cs_test_", StringComparison.Ordinal) : stripe.TestMode;
        var site = Uri.TryCreate(options.SiteUrl, UriKind.Absolute, out var url) ? url.Host : null;
        return new PrivateFile(new MemoryStream(ReceiptPdf.Draw(new Receipt(
            ReceiptPdf.NumberFor(p.Id, p.CreatedAt), p.CreatedAt, billedTo, item, detail, p.AmountCents, p.Currency, test, site))), "application/pdf");
    }
}
