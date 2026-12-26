using JobRotator.Api.Domain;

namespace JobRotator.Api.Rotation;

/// <summary>Who can be offered an opening. Port of src/lib/platform/rotation.ts (matchTier to isEligible).</summary>
public static class Eligibility
{
    /// <summary>
    /// 0, 1 or 2 when the member's first, second or third skill fits the role: its field, and its niche when the role
    /// names one. A role open to anyone fits everyone equally (0). Otherwise null.
    /// </summary>
    public static int? MatchTier(Member member, Opening opening)
    {
        if (opening.OpenToAnyone) return 0;
        for (var i = 0; i < member.Skills.Count && i <= 2; i++)
        {
            var skill = member.Skills[i];
            if (skill.Field == opening.Field && (opening.Niche is null || Niches.Matches(skill.Title, opening.Niche))) return i;
        }
        return null;
    }

    public static bool Applied(Member member, Opening opening) => opening.Applicants.Any(a => a.MemberId == member.Id);

    /// <summary>
    /// Whether applying would put the member in this role's line: they are not in it yet, and they meet its hard
    /// requirements (certificates, hours, location, start date). Being on a stint or a placement now does not stop
    /// them: the application waits until they are free.
    /// </summary>
    public static bool CanApply(Member member, Opening opening)
    {
        var entry = opening.Queue.FirstOrDefault(e => e.MemberId == member.Id);
        if (opening.Status != OpeningStatus.Open || Applied(member, opening) || entry is { LeftLine: false }) return false;
        var free = member.Status is MemberStatus.Placed ? member with { Status = MemberStatus.Available } : member;
        // They left this line themselves, so applying is how they come back to it.
        if (entry is not null) return IsEligible(free, opening);
        return !IsEligible(free, opening) && IsEligible(free, opening with { Applicants = [.. opening.Applicants, new Application(member.Id, default)] });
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

    private static string Key(string name) => Niches.Key(name);

    private static bool BasicEligibility(Member member, Opening opening)
    {
        if (member.Status != MemberStatus.Available) return false;
        // Nobody is offered work before they have signed the agreement (and confirmed their phone, while that check is on).
        if (!TrustRules.FinishedJoining(member.Agreement is not null, member.PhoneVerifiedAt is not null)) return false;
        // Applying stands in for a skill match and for the kinds of work they chose; the hard requirements below still apply.
        var applied = Applied(member, opening);
        if (MatchTier(member, opening) is null && !applied) return false;
        if (!applied && !member.Kinds.Contains(opening.Kind)) return false;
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
