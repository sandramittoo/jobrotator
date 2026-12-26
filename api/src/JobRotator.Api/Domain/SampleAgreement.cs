namespace JobRotator.Api.Domain;

/// <summary>
/// Version 1 of the member agreement, added by the MemberTrust migration. A placeholder so signing works from day one:
/// staff publish the real agreement from the admin view, which adds version 2. Keep in step with src/lib/platform/agreement.ts.
/// </summary>
public static class SampleAgreement
{
    public const int Version = 1;

    public const string Title = "Member agreement (sample)";

    public const string Body = """
        This is a sample agreement, written to show how signing works. Job Rotator will replace it with its real member agreement. It is not legal advice.

        ## What Job Rotator does
        Job Rotator keeps a fair line for openings at companies in Ontario. When an opening matches your skills, it is offered to you in turn. Job Rotator is not your employer: the company that takes you on for a placement is.

        ## What you agree to
        - Everything on your profile is true, including your skills, certificates and work history.
        - You have one Job Rotator account. Your confirmed phone number is how we keep it that way.
        - You answer offers before the deadline. If you say yes, you turn up, or you tell us as early as you can if something changes.
        - You follow the workplace rules, safety instructions and reasonable directions of the company you are placed with.
        - You keep your contact details up to date.

        ## How the line works
        - Your place is set by skill match, then city, then how long you have waited. Nobody can move you ahead by hand, and your plan never changes your place.
        - For a rotation role, the company chooses who joins its group. After that, turns go to whoever has waited longest.
        - Saying no to an offer passes it to the next person. It never costs you your place in other lines.
        - After a placement you go to the back of the line and can be offered work again.

        ## Pay
        The company you are placed with pays you for the work you do, at the rate shown on the offer. Tell us straight away if you are not paid what was agreed.

        ## Your information
        A company sees your first name when it offers you work, when you apply to its role, or when you are in line for its rotation group. It can then open the resume on your profile, if you add one, including any contact details you put in it. Nobody else in the line sees them. The privacy policy explains the rest.

        ## Ending this agreement
        You can pause or close your account at any time. Job Rotator can suspend an account that breaks this agreement, after telling you why.

        By typing your full name and signing, you agree to this member agreement.
        """;
}
