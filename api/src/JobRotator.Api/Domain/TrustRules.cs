namespace JobRotator.Api.Domain;

/// <summary>What a member must do before being offered work.</summary>
public static class TrustRules
{
    /// <summary>
    /// Whether a phone number must be confirmed by a text code first. Off for now: a signed agreement is enough. To turn it
    /// on, set this and PHONE_CHECK in the site's src/lib/platform/phoneCheck.ts to true, and switch phone codes on in Clerk.
    /// </summary>
    public static readonly bool PhoneCheck = false;

    public static bool FinishedJoining(bool signed, bool phoneConfirmed) => signed && (phoneConfirmed || !PhoneCheck);
}
