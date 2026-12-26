using System.Text.Json;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using Microsoft.EntityFrameworkCore;

namespace JobRotator.Api.Services;

/// <summary>Emails after a yes (both sides), about work that ends or changes, about buyouts, and the worker's once-only reminders.</summary>
public partial class OfferNotifier
{
    /// <summary>How long a company gets before it is reminded that an accepted buyout is unpaid.</summary>
    private static readonly TimeSpan UnpaidGrace = TimeSpan.FromDays(3);

    private static readonly TimeSpan SignGrace = TimeSpan.FromDays(1);

    private const int ExpiryNoticeDays = 30;

    /// <summary>A pass sends at most this many of each reminder, so one agreement update never floods the mail service. The rest go in the next pass.</summary>
    private const int ReminderBatch = 40;

    private async Task SendWorkAsync(OfferEvent e, CancellationToken ct)
    {
        var row = await db.Openings.AsNoTracking().Include(o => o.QueueEntries).Include(o => o.Decisions).AsSplitQuery().FirstOrDefaultAsync(o => o.Id == e.OpeningId, ct);
        if (row is null) return;
        var company = await db.Employers.AsNoTracking().FirstAsync(c => c.Id == row.EmployerId, ct);
        var opening = Mapping.ToDomain(row);
        var today = Rotation.BusinessClock.Today(time.GetUtcNow());
        var member = e.MemberId == Guid.Empty ? null
            : await db.Members.AsNoTracking().Where(m => m.Id == e.MemberId).Select(m => new { m.Name, m.Email, m.Phone }).FirstOrDefaultAsync(ct);
        var what = $"{e.Kind} for opening {e.OpeningId}";

        switch (e.Kind)
        {
            case NoticeKind.RanDry:
                var missed = opening.Queue.Count(q => q.State == QueueState.Expired);
                await TrySendAsync(MailTemplates.RanDry(company.Email, company.Contact, opening.Title, missed, SiteUrl), what, ct);
                return;
            case NoticeKind.Finished:
                await TrySendAsync(MailTemplates.Finished(company.Email, company.Contact, opening.Title, SiteUrl), what, ct);
                return;
        }
        if (member is null) return;
        switch (e.Kind)
        {
            case NoticeKind.Booked:
                var entry = opening.Queue.FirstOrDefault(q => q.MemberId == e.MemberId);
                var (start, end) = (entry?.StintStart ?? opening.Start, entry?.StintStart is null ? opening.End : entry.StintEnd);
                var place = JsonSerializer.Serialize(opening.Location, Json.Options).Trim('"');
                await TrySendAsync(MailTemplates.BookedMember(member.Email, member.Name, opening.Title, company.Name, start, end, place, opening.Pay, company.Contact, company.Email, SiteUrl), what, ct);
                await TrySendAsync(MailTemplates.BookedCompany(company.Email, company.Contact, member.Name, member.Email, member.Phone, opening.Title, start, end,
                    opening.Status == OpeningStatus.Filled, SiteUrl), what, ct);
                break;
            case NoticeKind.WorkEnded:
                await TrySendAsync(MailTemplates.WorkEnded(member.Email, member.Name, opening.Title, company.Name, e.LastDay, SiteUrl), what, ct);
                break;
            case NoticeKind.PayRaised:
                await TrySendAsync(MailTemplates.PayRaised(member.Email, member.Name, opening.Title, company.Name, opening.Pay, SiteUrl), what, ct);
                break;
            case NoticeKind.WorkLeft:
                await TrySendAsync(MailTemplates.WorkLeft(company.Email, company.Contact, First(member.Name), opening.Title, e.LastDay, today, e.Reason, WhoCovers(opening, today), SiteUrl), what, ct);
                break;
        }
    }

    private static string First(string name) => name.Trim().Split(' ')[0];

    private string WhoCovers(Opening opening, DateOnly today)
    {
        if (opening.Status is OpeningStatus.Closed) return "This role is closed, so nobody else is being offered it.";
        var booked = opening.Queue.Where(e => e.State == QueueState.Accepted && e.StintStart > today).Min(e => e.StintStart);
        // An offer that is out may be for the turn after the one already booked, which is not who covers this.
        var offered = opening.Status == OpeningStatus.Open && opening.Queue.Any(e => e.State == QueueState.Offered)
            && (booked is null || Rotation.Queue.NextStintStart(opening, time.GetUtcNow()) < booked);
        return offered ? "The next person in line has been offered it, and has a set time to answer."
            : booked is { } day ? $"The next person is booked from {MailTemplates.Day(day)}."
            : "Nobody else is in line for it right now. New people who match join the line as they sign up.";
    }

    /// <summary>Tells the company what the member said to its buyout.</summary>
    public Task SendBuyoutAnsweredAsync(Guid buyoutId, CancellationToken ct) => AboutBuyoutAsync(buyoutId, b =>
        MailTemplates.BuyoutAnswered(b.CompanyEmail, b.Contact, First(b.Name), b.Row.Role, b.Row.AmountCents, b.Row.Status == BuyoutStatus.Accepted, SiteUrl), ct);

    /// <summary>Tells the member that an offer was withdrawn, or (<paramref name="accepted"/>) that one they had accepted fell through. The buyout itself is gone by now.</summary>
    public async Task SendBuyoutOffAsync(BuyoutEntity buyout, bool accepted, CancellationToken ct)
    {
        var to = (await MembersAsync([buyout.MemberId], ct)).GetValueOrDefault(buyout.MemberId);
        var company = await db.Employers.AsNoTracking().Where(e => e.Id == buyout.EmployerId).Select(e => e.Name).FirstOrDefaultAsync(ct);
        if (to is not null && company is not null) await TrySendAsync(MailTemplates.BuyoutOff(to.Email, to.Name, company, accepted, SiteUrl), $"buyout {buyout.Id}", ct);
    }

    private sealed record BuyoutParties(BuyoutEntity Row, string Name, string MemberEmail, string Company, string Contact, string CompanyEmail);

    private async Task<bool> AboutBuyoutAsync(Guid buyoutId, Func<BuyoutParties, MailMessage> mail, CancellationToken ct)
    {
        try
        {
            var row = await (from b in db.Buyouts.AsNoTracking()
                             where b.Id == buyoutId
                             join m in db.Members.AsNoTracking() on b.MemberId equals m.Id
                             join e in db.Employers.AsNoTracking() on b.EmployerId equals e.Id
                             select new BuyoutParties(b, m.Name, m.Email, e.Name, e.Contact, e.Email)).SingleOrDefaultAsync(ct);
            return row is not null && await TrySendAsync(mail(row), $"buyout {buyoutId}", ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Could not look up the details to email buyout {BuyoutId}", buyoutId);
            return false;
        }
    }

    /// <summary>Tells a member that staff could not accept their certificate, and why.</summary>
    public async Task SendCredentialRejectedAsync(CredentialEntity credential, CancellationToken ct)
    {
        var to = (await MembersAsync([credential.MemberId], ct)).GetValueOrDefault(credential.MemberId);
        if (to is not null) await TrySendAsync(MailTemplates.CredentialRejected(to.Email, to.Name, credential.Name, credential.RejectedReason ?? "", SiteUrl), $"credential {credential.Id}", ct);
    }

    /// <summary>Tells a member that a company gave them a reference.</summary>
    public async Task SendReferenceAsync(Guid memberId, string title, string company, CancellationToken ct)
    {
        var to = (await MembersAsync([memberId], ct)).GetValueOrDefault(memberId);
        if (to is not null) await TrySendAsync(MailTemplates.Reference(to.Email, to.Name, title, company, SiteUrl), $"reference for member {memberId}", ct);
    }

    /// <summary>
    /// The worker's reminders that go out once each: sign the agreement, a certificate about to expire, and a buyout a company has
    /// not paid. Each is claimed by one conditional update before its mail, so overlapping passes cannot send it twice.
    /// </summary>
    public async Task RemindOnceAsync(CancellationToken ct)
    {
        try
        {
            var now = time.GetUtcNow();
            var today = Rotation.BusinessClock.Today(now);

            var joinedBefore = now - SignGrace;
            var unsigned = await db.Members.AsNoTracking()
                .Where(m => m.AgreementVersion == null && m.SignRemindedAt == null && m.Joined < joinedBefore && m.Status != MemberStatus.Hired)
                .OrderBy(m => m.Joined).Take(ReminderBatch).Select(m => new { m.Id, m.Name, m.Email }).ToListAsync(ct);
            // Someone who signed before is being asked for a new version, not to finish joining.
            var ids = unsigned.Select(m => m.Id).ToArray();
            var signedBefore = (await db.AgreementSignatures.AsNoTracking().Where(s => ids.Contains(s.MemberId)).Select(s => s.MemberId).Distinct().ToListAsync(ct)).ToHashSet();
            foreach (var m in unsigned)
                if (await db.Members.Where(x => x.Id == m.Id && x.SignRemindedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.SignRemindedAt, now), ct) > 0)
                    await TrySendAsync(MailTemplates.SignAgreement(m.Email, m.Name, signedBefore.Contains(m.Id), SiteUrl), $"agreement reminder to member {m.Id}", ct);

            var until = today.AddDays(ExpiryNoticeDays);
            var expiring = await db.Credentials.AsNoTracking().Where(c => c.ExpiryRemindedAt == null && c.Expires >= today && c.Expires <= until)
                .Join(db.Members, c => c.MemberId, m => m.Id, (c, m) => new { c.Id, c.Name, Expires = c.Expires!.Value, Member = m.Name, m.Email })
                .OrderBy(x => x.Expires).Take(ReminderBatch).ToListAsync(ct);
            foreach (var c in expiring)
                if (await db.Credentials.Where(x => x.Id == c.Id && x.ExpiryRemindedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.ExpiryRemindedAt, now), ct) > 0)
                    await TrySendAsync(MailTemplates.CredentialExpiring(c.Email, c.Member, c.Name, c.Expires, SiteUrl), $"expiry reminder for credential {c.Id}", ct);

            var answeredBefore = now - UnpaidGrace;
            var unpaid = await db.Buyouts.AsNoTracking()
                .Where(b => b.Status == BuyoutStatus.Accepted && b.FundedAt == null && b.UnpaidRemindedAt == null && b.RespondedAt < answeredBefore)
                .OrderBy(b => b.RespondedAt).Take(ReminderBatch).Select(b => b.Id).ToListAsync(ct);
            foreach (var id in unpaid)
                if (await db.Buyouts.Where(b => b.Id == id && b.UnpaidRemindedAt == null).ExecuteUpdateAsync(s => s.SetProperty(b => b.UnpaidRemindedAt, now), ct) > 0)
                    await AboutBuyoutAsync(id, b => MailTemplates.BuyoutUnpaid(b.CompanyEmail, b.Contact, First(b.Name), b.Row.AmountCents, SiteUrl), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Could not send the once-only reminders");
        }
    }
}
