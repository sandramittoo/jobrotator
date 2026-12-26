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
            ], "Review them here", HireLink(siteUrl));

    /// <summary>The member said yes: when, where, and who to talk to.</summary>
    public static MailMessage BookedMember(
        string to, string memberName, string title, string employer, DateOnly start, DateOnly? end, string place, Pay? pay, string contact, string contactEmail, string? siteUrl) =>
        Member(to, $"You are booked: {title}", memberName,
            [
                $"You said yes to {title} with {employer}.",
                $"When: {Dates(start, end)}\nWhere: {place}\nPay: {PayText(pay)}",
                $"Your contact there is {contact}: {contactEmail}. They have your email and phone number too, and will tell you where to go and what time to start.",
                "If something comes up, let them know on your account as soon as you can so the next person can step in.",
            ], "See your work", AccountLink(siteUrl));

    /// <summary>To a company: someone said yes, with how to reach them.</summary>
    public static MailMessage BookedCompany(
        string to, string contact, string memberName, string memberEmail, string memberPhone, string title, DateOnly start, DateOnly? end, bool filled, string? siteUrl) =>
        Member(to, $"{First(memberName)} said yes: {title}", contact,
            [
                $"{memberName} is booked for {title}, {Dates(start, end)}.{(filled ? " That fills the role." : "")}",
                $"Email: {memberEmail}{(string.IsNullOrWhiteSpace(memberPhone) ? "" : $"\nPhone: {memberPhone}")}",
                "Get in touch to tell them where to go and what time to start. Please use their details only for this work.",
            ], "See the line", HireLink(siteUrl));

    /// <summary>To a company: someone left its work early, or will not be starting it.</summary>
    public static MailMessage WorkLeft(string to, string contact, string firstName, string title, DateOnly? lastDay, DateOnly today, string? reason, string next, string? siteUrl)
    {
        var paragraphs = new List<string>
        {
            lastDay is { } day
                ? $"{firstName} is ending their time on {title} early. Their last day {(day < today ? "was" : "is")} {Day(day)}."
                : $"{firstName} can no longer do {title} and will not be starting.",
        };
        if (!string.IsNullOrWhiteSpace(reason)) paragraphs.Add($"The reason given: {reason}");
        paragraphs.Add(next);
        return Member(to, lastDay is null ? $"{firstName} cannot start: {title}" : $"{firstName} is finishing early: {title}", contact, paragraphs, "See the line", HireLink(siteUrl));
    }

    /// <summary>To a member: the company ended their work early, or cancelled it before it started (no last day).</summary>
    public static MailMessage WorkEnded(string to, string memberName, string title, string employer, DateOnly? lastDay, string? siteUrl) =>
        Member(to, lastDay is null ? $"Cancelled: {title}" : $"Your work is ending early: {title}", memberName,
            [
                lastDay is { } day
                    ? $"{employer} is ending your time on {title} early. Your last day is {Day(day)}."
                    : $"{employer} has cancelled your place on {title}, so please do not go in.",
                "You will be offered other work as before, in your usual order.",
            ], "See your lines", AccountLink(siteUrl));

    public static MailMessage PayRaised(string to, string memberName, string title, string employer, Pay? pay, string? siteUrl) =>
        Member(to, $"Your pay has gone up: {title}", memberName,
            [$"{employer} has raised the pay for {title}, which you are booked on. It is now {PayText(pay)}."], "See your work", AccountLink(siteUrl));

    /// <summary>To a company: everyone in line has answered and the work is still open.</summary>
    public static MailMessage RanDry(string to, string contact, string title, int missed, string? siteUrl) =>
        Member(to, $"Nobody is left in line: {title}", contact,
            [
                $"Everyone in line for {title} has passed, missed the offer or taken other work, so it is still open.",
                (missed > 0 ? $"{(missed == 1 ? "One person" : $"{missed} people")} missed the offer, and you can offer it to them again. " : "")
                    + "You can also raise the pay or ask for less. New people who match join the line as they sign up.",
            ], "Open the role", HireLink(siteUrl));

    /// <summary>To a company: a role's end date has passed.</summary>
    public static MailMessage Finished(string to, string contact, string title, string? siteUrl) =>
        Member(to, $"{title} has finished", contact,
            [
                $"The end date for {title} has passed, so we closed it. It is off the job board and nobody is being offered it.",
                "You can give the people who worked with you a reference, or offer to hire them for good, under Your people.",
            ], "See your people", HireLink(siteUrl));

    /// <summary>To a company: what the member said to its buyout.</summary>
    public static MailMessage BuyoutAnswered(string to, string contact, string firstName, string role, long amountCents, bool accepted, string? siteUrl) =>
        Member(to, accepted ? $"{firstName} said yes to being hired" : $"{firstName} turned down your offer", contact,
            accepted
                ? [$"{firstName} has accepted your offer to hire them as {role}.", $"The next step is to pay the {Money(amountCents)} you promised them. You can pay by card under Payments."]
                : [$"{firstName} has turned down your offer to hire them as {role}. Nothing is owed, and they stay in rotation."],
            accepted ? $"Pay {Money(amountCents)}" : "See your people", HireLink(siteUrl, accepted ? "?tab=payments" : ""));

    /// <summary>To a company, once: it has not paid a buyout that was accepted days ago.</summary>
    public static MailMessage BuyoutUnpaid(string to, string contact, string firstName, long amountCents, string? siteUrl) =>
        Member(to, $"{firstName} is waiting for {Money(amountCents)}", contact,
            [
                $"{firstName} accepted your offer to hire them and left every other line for you. The {Money(amountCents)} you promised has not been paid yet.",
                "You can pay by card under Payments. If your plans have changed, reply to this email so we can put it right.",
            ], $"Pay {Money(amountCents)}", HireLink(siteUrl, "?tab=payments"));

    /// <summary>To a member: a company withdrew its offer to hire them, or one they accepted fell through.</summary>
    public static MailMessage BuyoutOff(string to, string memberName, string employer, bool accepted, string? siteUrl) =>
        Member(to, $"{employer} is no longer hiring you", memberName,
            [
                accepted ? $"Your hire by {employer} has not gone ahead, because they did not pay the buyout they promised." : $"{employer} has withdrawn its offer to hire you.",
                accepted ? "You are back in every line you match, with your place kept." : "Nothing else changes: you keep your place in every line.",
            ], "See your lines", AccountLink(siteUrl));

    /// <summary>To a member who cannot be offered work until they sign: a new version, or they never finished joining.</summary>
    public static MailMessage SignAgreement(string to, string memberName, bool newVersion, string? siteUrl) =>
        Member(to, newVersion ? "Please sign the updated member agreement" : "One step left before you can get offers", memberName,
            [
                newVersion ? "We have updated the member agreement." : "You have joined Job Rotator but have not signed the member agreement yet.",
                "You cannot be offered work until you sign it. It takes about a minute: read it, then type your name.",
            ], "Read and sign", AccountLink(siteUrl));

    public static MailMessage CredentialRejected(string to, string memberName, string credential, string reason, string? siteUrl) =>
        Member(to, $"We could not accept your {credential}", memberName,
            [$"We checked the file for your {credential} and could not accept it.", $"The reason: {reason}", "Add a new file on your profile and we will check it again."],
            "Add a new file", AccountLink(siteUrl));

    public static MailMessage CredentialExpiring(string to, string memberName, string credential, DateOnly expires, string? siteUrl) =>
        Member(to, $"Your {credential} expires {Day(expires)}", memberName,
            [$"Your {credential} expires on {Day(expires)}. After that you will not be offered work that asks for it.", "Once you have renewed it, put the new date and file on your profile."],
            "Update it", AccountLink(siteUrl));

    public static MailMessage Reference(string to, string memberName, string title, string employer, string? siteUrl) =>
        Member(to, $"{employer} gave you a reference", memberName, [$"{employer} has given you a reference for your work as {title}. It now shows on your profile and your member card."],
            "See your profile", AccountLink(siteUrl));

    /// <summary>To a member: Stripe could not take this month's membership.</summary>
    public static MailMessage PaymentFailed(string to, string memberName, string? siteUrl) =>
        Member(to, "Your membership payment did not go through", memberName,
            ["We could not take this month's membership payment from your card.", "Your place in every line is safe. Update your card and we will try again."],
            "Update your card", AccountLink(siteUrl));

    /// <summary>To someone who applied from the job board, so they have a record of it.</summary>
    public static MailMessage ApplicationCopy(string to, string name, string title, string employer, string? siteUrl) =>
        Member(to, $"We sent your application: {title}", name,
            [
                $"Your application for {title} has gone to {employer}, with your resume and contact details. If they want to talk, they will contact you directly.",
                "You can also join Job Rotator, and be offered work like this in turn without applying each time.",
            ], "See how it works", string.IsNullOrWhiteSpace(siteUrl) ? null : siteUrl.TrimEnd('/') + "/join");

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
                "If something has come up, give it up on your account as soon as you can so the next person can step in.",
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

    /// <summary>The company has paid the buyout in, so the member can send it to their bank account.</summary>
    public static MailMessage BuyoutFunded(string to, string memberName, string employer, long amountCents, string? siteUrl) =>
        Member(to, $"Your {Money(amountCents)} is ready", memberName,
            [
                $"{employer} has paid your {Money(amountCents)} startup money.",
                "Open Getting paid on your account to connect your bank account and send it there. Stripe handles your bank details, so we never see them.",
            ], "Get your money", string.IsNullOrWhiteSpace(siteUrl) ? null : siteUrl.TrimEnd('/') + "/account?tab=paid");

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

    private static string First(string name) => name.Trim().Split(' ')[0];

    private static string Dates(DateOnly start, DateOnly? end) => end is null ? $"from {Day(start)}" : end == start ? Day(start) : $"{Day(start)} to {Day(end.Value)}";

    private static string? HireLink(string? siteUrl, string query = "") => string.IsNullOrWhiteSpace(siteUrl) ? null : siteUrl.TrimEnd('/') + "/hire" + query;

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
