using System.Net;
using System.Text;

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

    /// <summary>Subjects carry what a visitor typed, so line breaks are folded into spaces.</summary>
    private static string OneLine(string value) =>
        string.Join(' ', value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
