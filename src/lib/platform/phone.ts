/**
 * Phone numbers as one canonical string, so "416-555-0100" and
 * "+1 (416) 555-0100" are the same person. Port of PhoneNumbers.ToE164 in
 * the API: keep the two identical.
 *
 * Ten digits, or eleven starting with 1, are North American (+1); a leading +
 * keeps the country code given. Null when it cannot be a phone number.
 */
export function toE164(raw: string | null | undefined): string | null {
  const text = (raw ?? "").trim();
  if (!text) return null;
  const digits = text.replace(/\D/g, "");
  if (text.startsWith("+")) return digits.length >= 8 && digits.length <= 15 && digits[0] !== "0" ? `+${digits}` : null;
  if (digits.length === 10) return `+1${digits}`;
  if (digits.length === 11 && digits[0] === "1") return `+${digits}`;
  return null;
}

/** "+14165550100" as "(416) 555-0100"; other countries keep their E.164 form. */
export function formatPhone(e164: string) {
  const m = /^\+1(\d{3})(\d{3})(\d{4})$/.exec(e164);
  return m ? `(${m[1]}) ${m[2]}-${m[3]}` : e164;
}
