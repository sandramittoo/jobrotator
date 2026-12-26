using System.Globalization;
using System.Reflection;
using JobRotator.Api.Domain;
using JobRotator.Api.Rotation;
using PdfSharp.Drawing;
using PdfSharp.Drawing.Layout;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace JobRotator.Api.Services;

/// <summary>What one receipt says.</summary>
/// <param name="BilledTo">Who paid, one line each. Empty when the reader is not known to be the buyer.</param>
/// <param name="Test">Paid with a test card, so the receipt must not pass for a real one.</param>
public sealed record Receipt(
    string Number, DateTimeOffset PaidAt, IReadOnlyList<string> BilledTo, string Item, string Detail, long AmountCents, string Currency, bool Test, string? Site);

/// <summary>Draws a payment's invoice and receipt as a one-page PDF, in the site's own typeface and colours.</summary>
public static class ReceiptPdf
{
    private const double Margin = 54;
    private static readonly XColor Ink = XColor.FromArgb(0x1b, 0x3a, 0x9a);
    private static readonly XBrush Text = new XSolidBrush(XColor.FromArgb(0x14, 0x1a, 0x2e));
    private static readonly XBrush Mute = new XSolidBrush(XColor.FromArgb(0x5f, 0x65, 0x77));
    private static readonly XBrush Gold = new XSolidBrush(XColor.FromArgb(0xf7, 0xee, 0xd8));
    private static readonly XBrush GoldText = new XSolidBrush(XColor.FromArgb(0x7a, 0x52, 0x00));
    private static readonly XPen Line = new(XColor.FromArgb(0xe6, 0xe8, 0xec), 1);

    static ReceiptPdf() => GlobalFontSettings.FontResolver ??= new Figtree();

    /// <summary>"JR-20261226-4F9A1C": the day it was paid in Toronto and the start of the payment's own id, so it never changes.</summary>
    public static string NumberFor(Guid paymentId, DateTimeOffset paidAt) =>
        $"JR-{BusinessClock.Today(paidAt):yyyyMMdd}-{paymentId.ToString("N")[..6].ToUpperInvariant()}";

    public static byte[] Draw(Receipt receipt)
    {
        // A line this typeface cannot write at all is left out rather than printed as empty boxes.
        var r = receipt with { BilledTo = [.. receipt.BilledTo.Select(Readable).OfType<string>()], Item = Readable(receipt.Item) ?? "Job Rotator", Detail = Readable(receipt.Detail) ?? "" };
        using var doc = new PdfDocument();
        doc.Info.Title = $"Receipt {r.Number}";
        doc.Info.Author = "Job Rotator";
        var page = doc.AddPage();
        page.Size = PdfSharp.PageSize.Letter;
        using (var g = XGraphics.FromPdfPage(page))
        {
            var (left, right) = (Margin, page.Width.Point - Margin);
            var width = right - left;

            using var logo = XImage.FromStream(Asset("logo.png"));
            g.DrawImage(logo, left, Margin, 42, 42);
            g.DrawString("Job Rotator", Bold(20), Text, new XPoint(left + 54, Margin + 20));
            if (r.Site is not null) g.DrawString(r.Site, Regular(10), Mute, new XPoint(left + 54, Margin + 36));
            g.DrawString("Receipt", Bold(28), new XSolidBrush(Ink), new XRect(left, Margin - 4, width, 34), XStringFormats.TopRight);
            g.DrawString("Invoice paid in full", Regular(10), Mute, new XRect(left, Margin + 27, width, 14), XStringFormats.TopRight);

            var y = Margin + 84;
            if (r.Test)
            {
                g.DrawRoundedRectangle(Gold, left, y, width, 30, 12, 12);
                g.DrawString("Test payment. No real money was charged, so this is not a real receipt.", Bold(10), GoldText,
                    new XRect(left + 14, y, width - 28, 30), XStringFormats.CenterLeft);
                y += 54;
            }

            var column = width / 2;
            var facts = Label(g, "Receipt number", left, y);
            g.DrawString(r.Number, Bold(12), Text, new XPoint(left, facts));
            facts = Label(g, "Date paid", left, facts + 24);
            g.DrawString(BusinessClock.Today(r.PaidAt).ToString("MMMM d, yyyy", CultureInfo.InvariantCulture), Bold(12), Text, new XPoint(left, facts));
            var billed = y;
            if (r.BilledTo.Count > 0)
            {
                billed = Label(g, "Billed to", left + column, y);
                for (var i = 0; i < r.BilledTo.Count; i++, billed += 17)
                    g.DrawString(Fit(g, r.BilledTo[i], i == 0 ? Bold(12) : Regular(11), column), i == 0 ? Bold(12) : Regular(11), i == 0 ? Text : Mute, new XPoint(left + column, billed));
            }

            y = Math.Max(facts, billed) + 34;
            g.DrawString("For", Regular(10), Mute, new XPoint(left, y));
            g.DrawString("Amount", Regular(10), Mute, new XRect(left, y - 10, width, 14), XStringFormats.TopRight);
            y += 12;
            g.DrawLine(Line, left, y, right, y);
            y += 26;
            var amount = Amount(r.AmountCents);
            g.DrawString(Fit(g, r.Item, Bold(13), width - 130), Bold(13), Text, new XPoint(left, y));
            g.DrawString(amount, Bold(13), Text, new XRect(left, y - 13, width, 18), XStringFormats.TopRight);
            new XTextFormatter(g).DrawString(r.Detail, Regular(11), Mute, new XRect(left, y + 8, width - 150, 48), XStringFormats.TopLeft);
            y += 66;
            g.DrawLine(Line, left, y, right, y);
            y += 34;
            g.DrawString($"Total paid ({r.Currency})", Bold(13), Text, new XPoint(left, y));
            g.DrawString(amount, Bold(22), new XSolidBrush(Ink), new XRect(left, y - 21, width, 28), XStringFormats.TopRight);

            var foot = page.Height.Point - Margin - 24;
            g.DrawLine(Line, left, foot, right, foot);
            g.DrawString("Paid by card through Stripe. Keep this for your records.", Regular(10), Mute, new XPoint(left, foot + 20));
        }
        using var file = new MemoryStream();
        doc.Save(file);
        return file.ToArray();
    }

    /// <summary>
    /// The text in letters Figtree has. It covers the Latin alphabets of Europe; a letter with more marks than that
    /// ("ễ") loses the ones it cannot show, and text in another script gives null.
    /// </summary>
    internal static string? Readable(string text)
    {
        const char lastLatin = '\u017F';
        var clean = new System.Text.StringBuilder();
        foreach (var c in text.Normalize(System.Text.NormalizationForm.FormC))
        {
            if (c <= lastLatin || (char.IsPunctuation(c) && c is '\u2018' or '\u2019' or '\u201C' or '\u201D' or '\u2013' or '\u2014')) { clean.Append(c); continue; }
            if (char.IsWhiteSpace(c)) { clean.Append(' '); continue; }
            var plain = c.ToString().Normalize(System.Text.NormalizationForm.FormD).FirstOrDefault(x => char.IsLetter(x) && x <= lastLatin);
            if (plain != default) clean.Append(plain);
            else if (char.IsLetter(c)) return null;
        }
        return clean.ToString();
    }

    private static double Label(XGraphics g, string text, double x, double y)
    {
        g.DrawString(text, Regular(10), Mute, new XPoint(x, y));
        return y + 17;
    }

    /// <summary>Shortens a long name with dots rather than letting it run off the page.</summary>
    private static string Fit(XGraphics g, string text, XFont font, double width)
    {
        if (g.MeasureString(text, font).Width <= width) return text;
        while (text.Length > 1 && g.MeasureString(text + "...", font).Width > width) text = text[..^1];
        return text.TrimEnd() + "...";
    }

    private static string Amount(long cents) => "$" + (cents / 100m).ToString("N2", CultureInfo.InvariantCulture);

    private static XFont Regular(double size) => new(Figtree.Family, size, XFontStyleEx.Regular);

    private static XFont Bold(double size) => new(Figtree.Family, size, XFontStyleEx.Bold);

    private static Stream Asset(string name) =>
        Assembly.GetExecutingAssembly().GetManifestResourceStream($"JobRotator.Api.Assets.{name}") ?? throw new InvalidOperationException($"{name} is not in the build.");

    /// <summary>The site's typeface, carried in the build: the server it runs on has no fonts installed.</summary>
    private sealed class Figtree : IFontResolver
    {
        public const string Family = "Figtree";

        public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) => new(isBold ? "Figtree-Bold.ttf" : "Figtree-Regular.ttf");

        public byte[]? GetFont(string faceName)
        {
            using var file = Asset(faceName);
            using var copy = new MemoryStream();
            file.CopyTo(copy);
            return copy.ToArray();
        }
    }
}
