using JobRotator.Api.Services;
using PdfSharp.Pdf.IO;
using Xunit;

namespace JobRotator.Tests.Services;

public class ReceiptPdfTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_receipt_is_one_page_even_with_long_and_accented_names(bool test)
    {
        var paid = new DateTimeOffset(2026, 12, 26, 4, 30, 0, TimeSpan.Zero);
        var id = Guid.Parse("4f9a1c00-0000-0000-0000-000000000000");
        var number = ReceiptPdf.NumberFor(id, paid);
        // Half past eleven at night in Toronto, so it is still the 25th there.
        Assert.Equal("JR-20261225-4F9A1C", number);

        var pdf = ReceiptPdf.Draw(new Receipt(
            number, paid, ["Zoë Élise Nguyễn-Beauchamp of a company with a name that runs on and on past the edge", "zoe@example.test"],
            "Contract buyout for Ada", "Line cook. Paid by Acme so Ada can be hired directly.", 150_000, "CAD", test, "www.jobrotator.com"));

        using var doc = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);
        Assert.Equal((1, $"Receipt {number}"), (doc.PageCount, doc.Info.Title));
        if (Environment.GetEnvironmentVariable("RECEIPT_OUT") is { } folder) File.WriteAllBytes(Path.Combine(folder, $"receipt-{(test ? "test" : "live")}.pdf"), pdf);
    }
}
