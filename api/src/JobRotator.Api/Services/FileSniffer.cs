namespace JobRotator.Api.Services;

/// <summary>Names a file's real type from its first bytes. A file's name and the client's Content-Type are never trusted.</summary>
public static class FileSniffer
{
    public const string Pdf = "application/pdf";
    public const string Jpeg = "image/jpeg";
    public const string Png = "image/png";
    public const string Docx = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    /// <summary>The longest signature checked, so callers only need to read this many bytes.</summary>
    public const int HeadLength = 8;

    private static ReadOnlySpan<byte> PdfMagic => "%PDF-"u8;
    private static ReadOnlySpan<byte> JpegMagic => [0xFF, 0xD8, 0xFF];
    private static ReadOnlySpan<byte> PngMagic => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static ReadOnlySpan<byte> ZipMagic => [0x50, 0x4B, 0x03, 0x04];

    /// <summary>The MIME type for a PDF, JPEG, PNG or DOCX signature, or null. Callers decide whether DOCX is allowed; a zip is only reported as DOCX, so it is not proof the file is a real document.</summary>
    public static string? Detect(ReadOnlySpan<byte> head)
    {
        if (head.StartsWith(PdfMagic)) return Pdf;
        if (head.StartsWith(JpegMagic)) return Jpeg;
        if (head.StartsWith(PngMagic)) return Png;
        if (head.StartsWith(ZipMagic)) return Docx;
        return null;
    }
}
