using JobRotator.Api.Domain;

namespace JobRotator.Api.Rotation;

/// <summary>Who can be offered an opening. Port of src/lib/platform/rotation.ts (matchTier to isEligible).</summary>
public static class Eligibility
{
    /// <summary>0, 1 or 2 when the opening's field is the member's first, second or third skill; otherwise null.</summary>
    public static int? MatchTier(Member member, Opening opening)
    {
        for (var i = 0; i < member.Skills.Count && i <= 2; i++)
        {
            if (member.Skills[i].Field == opening.Field) return i;
        }
        return null;
    }

    /// <summary>
    /// Required certificates this member does not hold, or that expire before the work starts.
    /// Names match loosely, so "Food handler cert." counts as "Food Handler Certificate".
    /// </summary>
    public static IReadOnlyList<string> MissingCredentials(Member member, Opening opening) =>
        opening.RequiredCredentials.Where(required =>
        {
            var want = Key(required);
            return !member.Credentials.Any(c =>
            {
                var have = Key(c.Name);
                var matches = have == want || have.Contains(want, StringComparison.Ordinal) || want.Contains(have, StringComparison.Ordinal);
                var current = c.Expires is null || c.Expires >= opening.Start;
                return have.Length > 2 && matches && current;
            });
        }).ToList();

    /// <summary>Everything except certificates lines up: tells a member which certificate would open a door.</summary>
    public static bool EligibleButForCredentials(Member member, Opening opening) =>
        BasicEligibility(member, opening) && MissingCredentials(member, opening).Count > 0;

    public static bool IsEligible(Member member, Opening opening) =>
        BasicEligibility(member, opening) && MissingCredentials(member, opening).Count == 0;

    private static string Key(string name) =>
        new(name.ToLowerInvariant().Where(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9')).ToArray());

    private static bool BasicEligibility(Member member, Opening opening)
    {
        if (member.Status != MemberStatus.Available) return false;
        if (MatchTier(member, opening) is null) return false;
        if (!member.Kinds.Contains(opening.Kind)) return false;
        if (member.Hours != Hours.Either && member.Hours == Hours.Full != (opening.Hours == OpeningHours.Full)) return false;
        if (member.AvailableFrom > opening.Start) return false;
        // Unpaid roles only go to people who chose volunteering, and the
        // volunteer plan is for unpaid community roles only.
        var volunteers = member.Plan == MembershipId.Volunteer || member.Groups.Contains(Group.Volunteer);
        if (opening.Pay is null && !volunteers) return false;
        if (member.Plan == MembershipId.Volunteer && opening.Pay is not null) return false;
        return opening.Workplace == Workplace.Remote || member.Location == opening.Location || member.AnyLocation;
    }
}
