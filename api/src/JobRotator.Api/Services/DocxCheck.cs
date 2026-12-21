using System.IO.Compression;

namespace JobRotator.Api.Services;

/// <summary>
/// A .docx is a zip, and its first bytes say only that. Before a CV is stored and mailed to staff, this opens it and
/// checks it is a Word document with no macros or ActiveX controls: the parts that let a document run code.
/// </summary>
public static class DocxCheck
{
    /// <summary>A real CV has a few dozen parts. Thousands is a zip bomb or not a CV.</summary>
    private const int MaxEntries = 1000;
    private const long MaxContentTypesBytes = 1 << 20;

    public static bool IsPlainWordDocument(Stream content)
    {
        try
        {
            using var zip = new ZipArchive(content, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.Entries.Count > MaxEntries) return false;
            var names = zip.Entries.Select(e => e.FullName.Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!names.Contains("[Content_Types].xml") || !names.Contains("word/document.xml")) return false;
            if (names.Any(n => n.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase)
                    || n.StartsWith("word/activeX/", StringComparison.OrdinalIgnoreCase)))
                return false;

            // A macro-enabled document (.docm) renamed to .docx still declares itself here.
            var types = zip.Entries.First(e => e.FullName.Equals("[Content_Types].xml", StringComparison.OrdinalIgnoreCase));
            if (types.Length > MaxContentTypesBytes) return false;
            using var reader = new StreamReader(types.Open());
            return !reader.ReadToEnd().Contains("macroEnabled", StringComparison.OrdinalIgnoreCase);
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }
}
