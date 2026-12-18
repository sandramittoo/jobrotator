using JobRotator.Api.Config;
using JobRotator.Api.Data;
using JobRotator.Api.Engine;
using JobRotator.Api.Rotation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace JobRotator.Api.Services;

/// <summary>
/// Emails people the offers the engine just made. Call it after the engine's transaction has committed:
/// a mail that fails to send must never undo or fail the change that caused it, so failures are logged and swallowed.
/// </summary>
public class OfferNotifier(AppDbContext db, IMailer mailer, IOptions<AppOptions> options, ILogger<OfferNotifier> log)
{
    public async Task SendAsync(IReadOnlyList<OfferEvent> offers, CancellationToken ct)
    {
        if (offers.Count == 0) return;
        try
        {
            await SendAllAsync(offers, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Could not look up the details to email {Count} offers", offers.Count);
        }
    }

    private async Task SendAllAsync(IReadOnlyList<OfferEvent> offers, CancellationToken ct)
    {
        var memberIds = offers.Select(o => o.MemberId).Distinct().ToArray();
        var openingIds = offers.Select(o => o.OpeningId).Distinct().ToArray();
        var members = await db.Members.AsNoTracking().Where(m => memberIds.Contains(m.Id))
            .Select(m => new { m.Id, m.Name, m.Email }).ToDictionaryAsync(m => m.Id, ct);
        var openings = await db.Openings.AsNoTracking().Where(o => openingIds.Contains(o.Id))
            .Select(o => new { o.Id, o.Title, o.Start }).ToDictionaryAsync(o => o.Id, ct);
        var site = options.Value.SiteUrl?.TrimEnd('/');

        foreach (var offer in offers)
        {
            if (!members.TryGetValue(offer.MemberId, out var member) || !openings.TryGetValue(offer.OpeningId, out var opening)) continue;
            try
            {
                var by = TimeZoneInfo.ConvertTime(offer.RespondBy, BusinessClock.Zone).ToString("MMMM d 'at' h:mm tt");
                var first = member.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? member.Name;
                var link = site is null ? "" : $"\n\nAnswer here: {site}/account";
                var text = $"Hi {first},\n\nYou are next in line for {opening.Title}, starting {opening.Start:MMMM d}. " +
                           $"Please accept or pass by {by} (Toronto time). If you do not answer, the offer moves to the next person.{link}";
                var html = "<p>" + string.Join("</p><p>", System.Net.WebUtility.HtmlEncode(text).Split("\n\n")) + "</p>";
                await mailer.SendAsync(new MailMessage([member.Email], $"You have an offer: {opening.Title}", html, text, null, []), ct);
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Could not email offer for opening {OpeningId} to member {MemberId}", offer.OpeningId, offer.MemberId);
            }
        }
    }
}
