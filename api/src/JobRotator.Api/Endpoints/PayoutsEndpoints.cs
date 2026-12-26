using JobRotator.Api.Auth;
using JobRotator.Api.Config;
using JobRotator.Api.Data;
using JobRotator.Api.Domain;
using JobRotator.Api.Http;
using JobRotator.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace JobRotator.Api.Endpoints;

/// <summary>
/// How a member is paid their buyout: they connect a bank account through Stripe, which checks who they are and holds the
/// bank details (this API never sees them), and send themselves the money once the company has paid it in.
/// </summary>
public static class PayoutsEndpoints
{
    private const string Failed = "We could not reach our payment provider. Nothing was changed. Please try again.";

    public static void MapPayouts(this RouteGroupBuilder v1)
    {
        var me = v1.MapGroup("/me").RequireAuthorization(Policies.Member).RequireRateLimiting(RateLimiting.UserWrites);
        me.MapGet("/payouts", MineAsync);
        me.MapPost("/payouts/account", OpenAccountAsync);
        me.MapPost("/buyouts/{id:guid}/payout", PayOutAsync);
    }

    /// <summary><c>account</c> is null until they start. <c>ready</c> means money can be sent to it.</summary>
    private static async Task<IResult> MineAsync(CurrentUser user, AppDbContext db, IStripeGateway stripe, ILogger<IStripeGateway> log, CancellationToken ct)
    {
        var memberId = await user.MemberIdAsync();
        var accountId = await db.Members.AsNoTracking().Where(m => m.Id == memberId).Select(m => m.PayoutAccountId).FirstOrDefaultAsync(ct);
        var account = stripe.PayoutsEnabled && accountId is not null ? await AskAsync(() => stripe.GetPayoutAccountAsync(accountId, ct), log) : null;
        return Envelope.Ok(new { enabled = stripe.PayoutsEnabled, testMode = stripe.TestMode, account });
    }

    /// <summary>The Stripe page to go to: setting the account up, finishing it, or looking after one that is ready.</summary>
    private static async Task<IResult> OpenAccountAsync(
        CurrentUser user, AppDbContext db, IStripeGateway stripe, IOptions<AppOptions> options, ILogger<IStripeGateway> log, CancellationToken ct)
    {
        if (!stripe.PayoutsEnabled) throw NotOn();
        var memberId = await user.MemberIdAsync();
        var member = await db.Members.FirstOrDefaultAsync(m => m.Id == memberId, ct) ?? throw ApiException.NotFound();

        var account = member.PayoutAccountId is { } id ? await AskAsync(() => stripe.GetPayoutAccountAsync(id, ct), log) : null;
        if (account is { Ready: true })
            return Envelope.Ok(new { url = await AskAsync(() => stripe.PayoutDashboardAsync(member.PayoutAccountId!, ct), log) });
        if (account is null)
        {
            // None yet, or one this Stripe account does not know (after moving from test to live keys, say).
            member.PayoutAccountId = await AskAsync(() => stripe.CreatePayoutAccountAsync(memberId, member.Email, replaces: member.PayoutAccountId, ct), log);
            await db.SaveChangesAsync(ct);
        }
        var page = $"{(options.Value.SiteUrl ?? throw new InvalidOperationException("SITE_URL is not set.")).TrimEnd('/')}/account?payouts=";
        return Envelope.Ok(new { url = await AskAsync(() => stripe.PayoutSetupAsync(member.PayoutAccountId!, page + "done", page + "again", ct), log) });
    }

    /// <summary>
    /// Sends a paid-in buyout to the member's own account. The row stays locked until it is settled, so a second click, or
    /// staff marking it as paid by hand in the same moment, cannot pay it twice.
    /// </summary>
    private static async Task<IResult> PayOutAsync(
        Guid id, CurrentUser user, AppDbContext db, IStripeGateway stripe, TimeProvider time, ILogger<IStripeGateway> log, CancellationToken ct)
    {
        if (!stripe.PayoutsEnabled) throw NotOn();
        var memberId = await user.MemberIdAsync();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var buyout = await db.Buyouts.FromSql($"SELECT * FROM buyouts WHERE id = {id} AND member_id = {memberId} FOR UPDATE").SingleOrDefaultAsync(ct)
            ?? throw ApiException.NotFound();
        if (buyout.Status == BuyoutStatus.Paid) throw ApiException.Conflict("This money has already been sent to you.");
        if (buyout.Status != BuyoutStatus.Accepted || buyout.FundedAt is null)
            throw ApiException.Conflict("The company has not paid this in yet. You can send it to your account once it has.");

        var accountId = await db.Members.Where(m => m.Id == memberId).Select(m => m.PayoutAccountId).FirstAsync(ct);
        if (accountId is null || await AskAsync(() => stripe.GetPayoutAccountAsync(accountId, ct), log) is not { Ready: true })
            throw ApiException.Conflict("Finish connecting your bank account first.");
        // One live buyout per company and person, so its payment is the first one between the two.
        var session = await db.Payments.AsNoTracking()
            .Where(p => p.Kind == "buyout" && p.Status == "paid" && p.EmployerId == buyout.EmployerId && p.MemberId == memberId)
            .OrderBy(p => p.CreatedAt).Select(p => p.StripeSessionId).FirstOrDefaultAsync(ct)
            ?? throw ApiException.Conflict("We could not find the company's payment. Please contact us and we will sort it out.");

        buyout.TransferId = await AskAsync(() => stripe.SendBuyoutAsync(id, session, accountId, ct), log);
        buyout.Status = BuyoutStatus.Paid;
        buyout.PaidAt = time.GetUtcNow();
        db.Record(time, user.ClerkId, "buyout.payout", id.ToString());
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Envelope.Ok(new { buyout = (await BuyoutsEndpoints.ViewsAsync(db, db.Buyouts.Where(b => b.Id == id), ct)).Single() });
    }

    private static ApiException NotOn() => new(503, "Paying into bank accounts is not switched on yet.");

    /// <summary>Whatever goes wrong at Stripe is logged here and told to the member in plain words.</summary>
    private static async Task<T> AskAsync<T>(Func<Task<T>> ask, ILogger log)
    {
        try
        {
            return await ask();
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or ApiException))
        {
            log.LogError(ex, "Stripe could not answer about a payout");
            throw ApiException.Upstream(Failed);
        }
    }
}
