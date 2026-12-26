using JobRotator.Api.Config;
using JobRotator.Api.Data;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace JobRotator.Api.Services;

/// <summary>
/// Emails members about offers, reminders and buyouts. Call it after the change that caused the mail has committed:
/// a mail that fails to send must never undo or fail that change, so failures are logged and swallowed.
/// </summary>
public partial class OfferNotifier(AppDbContext db, IMailer mailer, IOptions<AppOptions> options, TimeProvider time, ILogger<OfferNotifier> log)
{
    /// <summary>The last stretch of an offer in which the reminder goes out.</summary>
    private static readonly TimeSpan ReminderLead = TimeSpan.FromHours(2);

    /// <summary>Offers shorter than this are reminded at half their window instead, so a reminder never lands right after the offer.</summary>
    private static readonly TimeSpan ShortWindow = TimeSpan.FromHours(4);

    private string? SiteUrl => options.Value.SiteUrl;

    /// <summary>Sends everything the engine reported: offers to members, and what happened to work and lines to whoever it concerns.</summary>
    public async Task SendAsync(IReadOnlyList<OfferEvent> offers, CancellationToken ct)
    {
        if (offers.Count == 0) return;
        try
        {
            var memberIds = offers.Select(o => o.MemberId).Distinct().ToArray();
            var openingIds = offers.Select(o => o.OpeningId).Concat(offers.Where(o => o.Because is not null).Select(o => o.Because!.Value)).Distinct().ToArray();
            var members = await MembersAsync(memberIds, ct);
            var openings = await OpeningsAsync(openingIds, ct);

            var today = Rotation.BusinessClock.Today(time.GetUtcNow());
            foreach (var offer in offers)
            {
                if (offer.Kind == NoticeKind.ToReview)
                {
                    await SendToReviewAsync(offer, ct);
                    continue;
                }
                if (offer.Kind is NoticeKind.Booked or NoticeKind.WorkLeft or NoticeKind.WorkEnded or NoticeKind.PayRaised or NoticeKind.RanDry or NoticeKind.Finished)
                {
                    await SendWorkAsync(offer, ct);
                    continue;
                }
                if (!members.TryGetValue(offer.MemberId, out var member) || !openings.TryGetValue(offer.OpeningId, out var opening)) continue;
                var mail = offer.Kind switch
                {
                    NoticeKind.InGroup => MailTemplates.InGroup(member.Email, member.Name, opening.Title, opening.Employer, offer.Turn, offer.Of, opening.StintWeeks ?? 0, SiteUrl),
                    NoticeKind.BackInLine => MailTemplates.BackInLine(member.Email, member.Name, opening.Title, opening.Employer, SiteUrl),
                    NoticeKind.LeftGroup => MailTemplates.LeftGroup(member.Email, member.Name, opening.Title, opening.Employer,
                        offer.Because is { } other && openings.TryGetValue(other, out var took) ? (took.Title, took.Employer) : null, SiteUrl),
                    _ when opening.StintWeeks is { } weeks => RotationOffer(member, opening, weeks, today, offer.RespondBy),
                    _ => MailTemplates.Offer(member.Email, member.Name, opening.Title, opening.Employer, opening.Start, opening.Pay, offer.RespondBy, SiteUrl),
                };
                await TrySendAsync(mail, $"{offer.Kind} for opening {offer.OpeningId} to member {offer.MemberId}", ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Could not look up the details to email {Count} offers", offers.Count);
        }
    }

    /// <summary>Tells the company that people are waiting for it to accept them into a rotation group.</summary>
    private async Task SendToReviewAsync(OfferEvent review, CancellationToken ct)
    {
        var to = await (from o in db.Openings.AsNoTracking()
                        where o.Id == review.OpeningId
                        join e in db.Employers.AsNoTracking() on o.EmployerId equals e.Id
                        select new { o.Title, e.Contact, e.Email }).SingleOrDefaultAsync(ct);
        if (to is null) return;
        await TrySendAsync(MailTemplates.ToReview(to.Email, to.Contact, to.Title, review.Of, SiteUrl), $"people to review for opening {review.OpeningId}", ct);
    }

    /// <summary>
    /// Sends "your offer ends soon" for every open offer that has reached its reminder time and has not had one.
    /// An offer is claimed by one conditional update before its mail goes out, so overlapping passes cannot send it twice
    /// (and a mail that then fails is not retried: one reminder at most, as promised). Returns how many were sent.
    /// </summary>
    public async Task<int> RemindAsync(CancellationToken ct)
    {
        try
        {
            var now = time.GetUtcNow();
            var open = await db.QueueEntries.AsNoTracking()
                .Where(q => q.State == QueueState.Offered && q.RemindedAt == null && q.OfferedAt != null && q.RespondBy > now)
                .Select(q => new { q.OpeningId, q.MemberId, OfferedAt = q.OfferedAt!.Value, RespondBy = q.RespondBy!.Value })
                .ToListAsync(ct);
            var due = open.Where(q => q.RespondBy - now <= ReminderWindow(q.RespondBy - q.OfferedAt)).ToList();
            if (due.Count == 0) return 0;

            var members = await MembersAsync(due.Select(q => q.MemberId).Distinct().ToArray(), ct);
            var openings = await OpeningsAsync(due.Select(q => q.OpeningId).Distinct().ToArray(), ct);

            var sent = 0;
            foreach (var q in due)
            {
                // Read the clock again: earlier mails in this loop take time, and an offer that has run out since the
                // select must not get an "ends soon" mail.
                var claimTime = time.GetUtcNow();
                var claimed = await db.QueueEntries.Where(e =>
                        e.OpeningId == q.OpeningId && e.MemberId == q.MemberId && e.State == QueueState.Offered
                        && e.RemindedAt == null && e.OfferedAt == q.OfferedAt && e.RespondBy > claimTime)
                    .ExecuteUpdateAsync(set => set.SetProperty(e => e.RemindedAt, claimTime), ct);
                if (claimed == 0 || !members.TryGetValue(q.MemberId, out var member) || !openings.TryGetValue(q.OpeningId, out var opening)) continue;
                var mail = MailTemplates.Reminder(member.Email, member.Name, opening.Title, opening.Employer, q.RespondBy, SiteUrl);
                if (await TrySendAsync(mail, $"reminder for opening {q.OpeningId} to member {q.MemberId}", ct)) sent++;
            }
            return sent;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Could not send offer reminders");
            return 0;
        }
    }

    /// <summary>The offer for the next stint: the dates a yes would book now.</summary>
    private MailMessage RotationOffer(MemberContact member, OpeningSummary opening, int weeks, DateOnly today, DateTimeOffset respondBy)
    {
        var (start, end) = Rotation.Queue.NextStint(opening.Start, opening.End, weeks, opening.Booked ?? [], today);
        return MailTemplates.Offer(member.Email, member.Name, opening.Title, opening.Employer, start, opening.Pay, respondBy, SiteUrl, end);
    }

    /// <summary>
    /// Sends "your stint starts soon" for every booked stint that starts within two days and has not had one, claimed
    /// first as reminders are. A stint booked in the last half day is left alone: its yes was the reminder.
    /// </summary>
    public async Task<int> RemindStintsAsync(CancellationToken ct)
    {
        try
        {
            var now = time.GetUtcNow();
            var today = Rotation.BusinessClock.Today(now);
            var soon = today.AddDays(2);
            var settledBefore = now.AddHours(-12);
            var due = await db.QueueEntries.AsNoTracking()
                .Where(q => q.State == QueueState.Accepted && q.StintRemindedAt == null && q.StintStart >= today && q.StintStart <= soon
                    && q.StintEnd != null && q.RespondedAt < settledBefore)
                .Select(q => new { q.OpeningId, q.MemberId, Start = q.StintStart!.Value, End = q.StintEnd!.Value })
                .ToListAsync(ct);
            if (due.Count == 0) return 0;

            var members = await MembersAsync(due.Select(q => q.MemberId).Distinct().ToArray(), ct);
            var openings = await OpeningsAsync(due.Select(q => q.OpeningId).Distinct().ToArray(), ct);
            var sent = 0;
            foreach (var q in due)
            {
                var claimed = await db.QueueEntries.Where(e =>
                        e.OpeningId == q.OpeningId && e.MemberId == q.MemberId && e.State == QueueState.Accepted
                        && e.StintRemindedAt == null && e.StintStart == q.Start)
                    .ExecuteUpdateAsync(set => set.SetProperty(e => e.StintRemindedAt, time.GetUtcNow()), ct);
                if (claimed == 0 || !members.TryGetValue(q.MemberId, out var member) || !openings.TryGetValue(q.OpeningId, out var opening)) continue;
                var mail = MailTemplates.StintSoon(member.Email, member.Name, opening.Title, opening.Employer, q.Start, q.End, SiteUrl);
                if (await TrySendAsync(mail, $"stint reminder for opening {q.OpeningId} to member {q.MemberId}", ct)) sent++;
            }
            return sent;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Could not send stint reminders");
            return 0;
        }
    }

    /// <summary>Tells a member that an employer has offered to hire them.</summary>
    public async Task SendBuyoutAsync(Guid buyoutId, CancellationToken ct)
    {
        try
        {
            var row = await (from b in db.Buyouts.AsNoTracking()
                             where b.Id == buyoutId
                             join m in db.Members.AsNoTracking() on b.MemberId equals m.Id
                             join e in db.Employers.AsNoTracking() on b.EmployerId equals e.Id
                             select new { m.Name, m.Email, Employer = e.Name, b.Role, b.AmountCents, b.Message }).SingleOrDefaultAsync(ct);
            if (row is null) return;
            await TrySendAsync(MailTemplates.Buyout(row.Email, row.Name, row.Employer, row.Role, row.AmountCents, row.Message, SiteUrl), $"buyout {buyoutId}", ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Could not look up the details to email buyout {BuyoutId}", buyoutId);
        }
    }

    /// <summary>Two hours before the end of the offer, or half of it when the whole offer is shorter than four hours.</summary>
    private static TimeSpan ReminderWindow(TimeSpan window) => window < ShortWindow ? window / 2 : ReminderLead;

    private async Task<bool> TrySendAsync(MailMessage mail, string what, CancellationToken ct)
    {
        try
        {
            await mailer.SendAsync(mail, ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Could not email {What}", what);
            return false;
        }
    }

    private Task<Dictionary<Guid, MemberContact>> MembersAsync(Guid[] ids, CancellationToken ct) =>
        db.Members.AsNoTracking().Where(m => ids.Contains(m.Id)).Select(m => new MemberContact(m.Id, m.Name, m.Email)).ToDictionaryAsync(m => m.Id, ct);

    private Task<Dictionary<Guid, OpeningSummary>> OpeningsAsync(Guid[] ids, CancellationToken ct) =>
        (from o in db.Openings.AsNoTracking()
         where ids.Contains(o.Id)
         join e in db.Employers.AsNoTracking() on o.EmployerId equals e.Id
         select new
         {
             o.Id, o.Title, Employer = e.Name, o.Start, o.End, o.PayAmount, o.PayPeriod, o.StintWeeks,
             Booked = o.QueueEntries.Where(q => q.State == QueueState.Accepted && q.StintStart != null && q.StintEnd != null).Select(q => new { q.StintStart, q.StintEnd }).ToList(),
         })
        .ToDictionaryAsync(o => o.Id, o => new OpeningSummary(o.Title, o.Employer, o.Start,
            o.PayAmount is { } amount && o.PayPeriod is { } period ? new Pay(amount, period) : null, o.End, o.StintWeeks,
            [.. o.Booked.Select(b => (b.StintStart!.Value, b.StintEnd!.Value))]), ct);

    private sealed record MemberContact(Guid Id, string Name, string Email);

    private sealed record OpeningSummary(string Title, string Employer, DateOnly Start, Pay? Pay, DateOnly? End = null, int? StintWeeks = null,
        IReadOnlyList<(DateOnly Start, DateOnly End)>? Booked = null);
}
