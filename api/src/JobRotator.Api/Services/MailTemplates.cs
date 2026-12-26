using System.Globalization;
using System.Net;
using System.Text;
using JobRotator.Api.Domain;
using JobRotator.Api.Rotation;

namespace JobRotator.Api.Services;

/// <summary>The words and layout of the emails the API sends.</summary>
public static class MailTemplates
{
    /// <summary>
    /// The table the team reads for a form or application: the same layout as <c>render</c> in src/lib/email.ts.
    /// Empty values are left out. The recipient is not known here, so <c>To</c> is empty and the caller sets it.
    /// </summary>
    public static MailMessage TeamNotification(string subject, IReadOnlyList<(string Label, string? Value)> fields, string? replyTo)
    {
        var shown = fields.Where(f => !string.IsNullOrEmpty(f.Value)).ToList();
        var oneLineSubject = OneLine(subject);

        var rows = new StringBuilder();
        foreach (var (label, value) in shown)
            rows.Append("<tr><td style=\"padding:8px 16px 8px 0;color:#6b6b6b;vertical-align:top;white-space:nowrap\">")
                .Append(WebUtility.HtmlEncode(label))
                .Append("</td><td style=\"padding:8px 0;color:#1b3a9a;white-space:pre-wrap\">")
                .Append(WebUtility.HtmlEncode(value))
                .Append("</td></tr>");

        var html = "<div style=\"font-family:Inter,Helvetica,Arial,sans-serif;max-width:560px;margin:0 auto;padding:24px\">\n" +
                   "  <p style=\"margin:0 0 4px;font-size:13px;color:#8a5a00;font-weight:600;letter-spacing:.08em;text-transform:uppercase\">Job Rotator website</p>\n" +
                   $"  <h1 style=\"margin:0 0 20px;font-size:22px;color:#1b3a9a\">{WebUtility.HtmlEncode(oneLineSubject)}</h1>\n" +
                   $"  <table style=\"border-collapse:collapse;font-size:15px;line-height:1.5\">{rows}</table>\n</div>";
        var text = string.Join("\n", shown.Select(f => $"{f.Label}: {f.Value}"));

        return new MailMessage([], oneLineSubject, html, text, replyTo, []);
    }

    /// <summary>"You have an offer": the member is next in line for an opening and has until <paramref name="respondBy"/> to answer.</summary>
    /// <paramref name="stintEnd"/> is set for a rotation role, whose offer is for one stint.
    public static MailMessage Offer(string to, string memberName, string title, string employer, DateOnly start, Pay? pay, DateTimeOffset respondBy, string? siteUrl, DateOnly? stintEnd = null) =>
        Member(to, $"You have an offer: {title}", memberName,
            [
                stintEnd is null ? $"You are next in line for {title} with {employer}." : $"It is your turn in the rotation for {title} with {employer}.",
                $"{(stintEnd is { } end ? $"Your stint: {Day(start)} to {Day(end)}" : $"Starts: {Day(start)}")}\nPay: {PayText(pay)}\nAnswer by {Moment(respondBy)} (Toronto time)",
                "If you do not answer in time, the offer moves to the next person in line.",
            ], "Accept or pass here", AccountLink(siteUrl));

    /// <summary>"Your offer ends soon": sent once per offer, when the time left runs short.</summary>
    public static MailMessage Reminder(string to, string memberName, string title, string employer, DateTimeOffset respondBy, string? siteUrl) =>
        Member(to, $"Your offer ends soon: {title}", memberName,
            [
                $"Your offer for {title} with {employer} ends soon.",
                $"Answer by {Moment(respondBy)} (Toronto time).",
                "If you do not answer in time, the offer moves to the next person in line.",
            ], "Accept or pass here", AccountLink(siteUrl));

    /// <summary>"You are in rotation": the member joined a rotation group, and this is their turn.</summary>
    public static MailMessage InGroup(string to, string memberName, string title, string employer, int turn, int of, int stintWeeks, string? siteUrl) =>
        Member(to, $"You are in rotation: {title}", memberName,
            [
                $"You are in the rotation group for {title} with {employer}.",
                $"Your turn: {Ordinal(turn)} of {of}. Each person works a stint of {stintWeeks} weeks, then the next person starts.",
                "We will email you when your stint is offered, and you will have time to accept or pass.",
            ], "See where you stand", AccountLink(siteUrl));

    /// <summary>To a company: people are waiting for it to accept them into a rotation group.</summary>
    public static MailMessage ToReview(string to, string contact, string title, int waiting, string? siteUrl) =>
        Member(to, $"{waiting} {(waiting == 1 ? "person" : "people")} to review: {title}", contact,
            [
                $"{(waiting == 1 ? "Someone is" : $"{waiting} people are")} waiting for you to accept them into the rotation group for {title}.",
                "Open the role to see their skills and resume, then accept the people you want in the group. Turns are only offered to people you accept.",
            ], "Review them here", string.IsNullOrWhiteSpace(siteUrl) ? null : siteUrl.TrimEnd('/') + "/hire");

    /// <summary>The member's stint ended and they are back in the role's line.</summary>
    public static MailMessage BackInLine(string to, string memberName, string title, string employer, string? siteUrl) =>
        Member(to, $"Your stint has ended: {title}", memberName,
            [
                $"Thank you for working your stint for {title} with {employer}.",
                "You are back in the line for this role and will get another turn after the people who have waited longer.",
                "You can be offered other work in the meantime.",
            ], "See your lines", AccountLink(siteUrl));

    /// <summary>
    /// The member left a rotation group without saying no: they took other work (<paramref name="took"/>), or people who
    /// have waited longer are now ahead of them. Either way they keep their place in the line.
    /// </summary>
    public static MailMessage LeftGroup(string to, string memberName, string title, string employer, (string Title, string Employer)? took, string? siteUrl) =>
        Member(to, $"Your place in the rotation has changed: {title}", memberName,
            [
                took is { } other
                    ? $"You said yes to {other.Title} with {other.Employer}, so you have left the rotation group for {title} with {employer} for now."
                    : $"People who have waited longer are now ahead of you in the line for {title} with {employer}, so you have left its rotation group for now.",
                "You keep your place in the line and will get a turn after the people who have waited longer. You do not need to do anything.",
                "We will email you if you join the group again, and when your stint is offered.",
            ], "See your lines", AccountLink(siteUrl));

    /// <summary>"Your stint starts soon": sent once, a day or two before a booked stint.</summary>
    public static MailMessage StintSoon(string to, string memberName, string title, string employer, DateOnly start, DateOnly end, string? siteUrl) =>
        Member(to, $"Your stint starts {Day(start)}: {title}", memberName,
            [
                $"Your stint for {title} with {employer} starts {Day(start)} and runs to {Day(end)}.",
                "If something has come up, contact us as soon as you can so the next person can step in.",
            ], "See the details", AccountLink(siteUrl));

    /// <summary>"1st", "2nd", "3rd", "4th"... for a place in a group of up to seven.</summary>
    public static string Ordinal(int n) => n + (n % 100 is >= 11 and <= 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    /// <summary>An employer wants to hire the member for good.</summary>
    public static MailMessage Buyout(string to, string memberName, string employer, string role, long amountCents, string message, string? siteUrl)
    {
        var paragraphs = new List<string>
        {
            $"{employer} would like to hire you as {role}.",
            $"They are offering {Money(amountCents)}.",
        };
        if (!string.IsNullOrWhiteSpace(message)) paragraphs.Add($"Their message to you: {message.Trim()}");
        paragraphs.Add("Accepting means you are hired by them. You can also turn it down.");
        return Member(to, $"{employer} would like to hire you", memberName, paragraphs, "Answer here", AccountLink(siteUrl));
    }

    /// <summary>To whoever bought an advert on the job board: it is paid, and what we need from them next.</summary>
    public static MailMessage AdvertPaid(string to, string? name, string package, string amount, string? siteUrl) =>
        Member(to, $"We have your payment: {package}", string.IsNullOrWhiteSpace(name) ? "there" : name,
            [
                $"Thank you. We received {amount} for a {package.ToLowerInvariant()} on the Job Rotator job board.",
                "We will email you soon to set it up. To save time, have the job title, location, pay and a short description ready.",
            ], "See the job board", string.IsNullOrWhiteSpace(siteUrl) ? null : siteUrl.TrimEnd('/') + "/jobs");

    /// <summary>"Fri 18 Dec, 3:00 pm" in Toronto time, the same whatever the server's culture or timezone.</summary>
    public static string Moment(DateTimeOffset at)
    {
        var local = TimeZoneInfo.ConvertTime(at, BusinessClock.Zone);
        return local.ToString("ddd d MMM, h:mm", CultureInfo.InvariantCulture) + (local.Hour < 12 ? " am" : " pm");
    }

    /// <summary>"Thu 24 Dec".</summary>
    public static string Day(DateOnly date) => date.ToString("ddd d MMM", CultureInfo.InvariantCulture);

    /// <summary>"$20", "$20.50" or "$2,500" from cents (the currency is always CAD).</summary>
    public static string Money(long cents) =>
        "$" + (cents % 100 == 0 ? (cents / 100).ToString("N0", CultureInfo.InvariantCulture) : (cents / 100m).ToString("N2", CultureInfo.InvariantCulture));

    public static string PayText(Pay? pay) => pay is null ? "Volunteer" : pay.Period == PayPeriod.Placement
        ? $"{Money(pay.Amount)} for the placement"
        : $"{Money(pay.Amount)} per {pay.Period.ToString().ToLowerInvariant()}";

    private static string? AccountLink(string? siteUrl) => string.IsNullOrWhiteSpace(siteUrl) ? null : siteUrl.TrimEnd('/') + "/account";

    /// <summary>
    /// A short email to one member: a greeting, paragraphs (a paragraph may hold several lines), and a link when the site address is known.
    /// Every value is encoded for the HTML part; the text part is the same words as typed.
    /// </summary>
    private static MailMessage Member(string to, string subject, string memberName, IReadOnlyList<string> paragraphs, string linkLabel, string? link)
    {
        var first = memberName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? memberName;
        var all = new List<string> { $"Hi {first}," };
        all.AddRange(paragraphs);

        var text = new StringBuilder(string.Join("\n\n", all));
        var html = new StringBuilder("<div style=\"font-family:Inter,Helvetica,Arial,sans-serif;max-width:560px;margin:0 auto;padding:24px;font-size:15px;line-height:1.5;color:#1b1b1b\">");
        foreach (var paragraph in all)
            html.Append("<p style=\"margin:0 0 16px\">").Append(WebUtility.HtmlEncode(paragraph).Replace("\n", "<br>")).Append("</p>");
        if (link is not null)
        {
            text.Append($"\n\n{linkLabel}: {link}");
            html.Append("<p style=\"margin:0\"><a href=\"").Append(WebUtility.HtmlEncode(link)).Append("\">").Append(WebUtility.HtmlEncode(linkLabel)).Append("</a></p>");
        }
        html.Append("</div>");

        return new MailMessage([to], OneLine(subject), html.ToString(), text.ToString(), null, []);
    }

    /// <summary>Subjects carry what a visitor typed, so line breaks are folded into spaces.</summary>
    private static string OneLine(string value) =>
        string.Join(' ', value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
