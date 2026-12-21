namespace JobRotator.Api.Domain;

/// <summary>Phone numbers as one canonical string, so "416-555-0100" and "+1 (416) 555-0100" are the same person. Port of toE164 in src/lib/platform/phone.ts.</summary>
public static class PhoneNumbers
{
    /// <summary>
    /// E.164 for a number as people type it. Ten digits, or eleven starting with 1, are North American (+1);
    /// a leading + keeps the country code given. Null when it cannot be a phone number.
    /// </summary>
    public static string? ToE164(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var text = raw.Trim();
        var digits = new string([.. text.Where(char.IsAsciiDigit)]);
        if (text.StartsWith('+')) return digits.Length is >= 8 and <= 15 && digits[0] != '0' ? "+" + digits : null;
        if (digits.Length == 10) return "+1" + digits;
        if (digits.Length == 11 && digits[0] == '1') return "+" + digits;
        return null;
    }
}
