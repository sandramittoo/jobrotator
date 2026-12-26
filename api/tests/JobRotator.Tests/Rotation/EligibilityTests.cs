using JobRotator.Api.Domain;
using JobRotator.Api.Rotation;
using JobRotator.Tests.Infrastructure;
using Xunit;

namespace JobRotator.Tests.Rotation;

public class EligibilityTests
{
    private const string FoodHandler = "Food Handler Certificate";

    private static Opening NeedsFoodHandler() =>
        Fixtures.Opening(o => o with { RequiredCredentials = [FoodHandler] });

    private static Member Holding(string name, DateOnly? expires = null) =>
        Fixtures.Member(m => m with { Credentials = [Fixtures.Credential(name, expires)] });

    [Fact]
    public void Nobody_is_eligible_before_signing_and_confirming_their_phone()
    {
        var opening = Fixtures.Opening();
        Assert.True(Eligibility.IsEligible(Fixtures.Member(), opening));
        Assert.False(Eligibility.IsEligible(Fixtures.Member(m => m with { Agreement = null }), opening));
        Assert.Equal(!TrustRules.PhoneCheck, Eligibility.IsEligible(Fixtures.Member(m => m with { PhoneVerifiedAt = null }), opening));
    }

    [Fact]
    public void Tiers_follow_skill_order()
    {
        var member = Fixtures.Member(m => m with
        {
            Skills = [new Skill(Category.Culinary, "Cook", 5), new Skill(Category.Tech, "Dev", 3), new Skill(Category.Finance, "Clerk", 1)],
        });

        Assert.Equal(0, Eligibility.MatchTier(member, Fixtures.Opening()));
        Assert.Equal(1, Eligibility.MatchTier(member, Fixtures.Opening(o => o with { Field = Category.Tech })));
        Assert.Equal(2, Eligibility.MatchTier(member, Fixtures.Opening(o => o with { Field = Category.Finance })));
        Assert.Null(Eligibility.MatchTier(member, Fixtures.Opening(o => o with { Field = Category.Healthcare })));
    }

    [Fact]
    public void Loose_certificate_names_match()
    {
        Assert.Empty(Eligibility.MissingCredentials(Holding("Food handler cert."), NeedsFoodHandler()));
    }

    [Fact]
    public void Expired_certificate_does_not_count()
    {
        var opening = NeedsFoodHandler();
        var member = Holding(FoodHandler, opening.Start.AddDays(-1));

        Assert.Equal([FoodHandler], Eligibility.MissingCredentials(member, opening));
    }

    [Fact]
    public void Certificate_expiring_on_the_start_day_still_counts()
    {
        var opening = NeedsFoodHandler();

        Assert.Empty(Eligibility.MissingCredentials(Holding(FoodHandler, opening.Start), opening));
    }

    [Fact]
    public void Two_letter_names_never_match()
    {
        Assert.Equal([FoodHandler], Eligibility.MissingCredentials(Holding("FH"), NeedsFoodHandler()));
    }

    [Fact]
    public void Paused_member_is_not_eligible()
    {
        var member = Fixtures.Member(m => m with { Status = MemberStatus.Paused });

        Assert.False(Eligibility.IsEligible(member, Fixtures.Opening()));
    }

    [Fact]
    public void Hours_must_fit_unless_either()
    {
        var part = Fixtures.Member(m => m with { Hours = Hours.Part });

        Assert.False(Eligibility.IsEligible(part, Fixtures.Opening(o => o with { Hours = OpeningHours.Full })));
        Assert.True(Eligibility.IsEligible(part, Fixtures.Opening(o => o with { Hours = OpeningHours.Part })));
        Assert.True(Eligibility.IsEligible(Fixtures.Member(), Fixtures.Opening(o => o with { Hours = OpeningHours.Full })));
    }

    [Fact]
    public void Kind_must_be_one_the_member_wants()
    {
        Assert.False(Eligibility.IsEligible(Fixtures.Member(), Fixtures.Opening(o => o with { Kind = WorkKind.Permanent })));
    }

    [Fact]
    public void Not_available_yet()
    {
        var opening = Fixtures.Opening();
        var later = Fixtures.Member(m => m with { AvailableFrom = opening.Start.AddDays(1) });
        var onTheDay = Fixtures.Member(m => m with { AvailableFrom = opening.Start });

        Assert.False(Eligibility.IsEligible(later, opening));
        Assert.True(Eligibility.IsEligible(onTheDay, opening));
    }

    [Fact]
    public void Unpaid_roles_only_for_volunteers()
    {
        var unpaid = Fixtures.Opening(o => o with { Pay = null });

        Assert.False(Eligibility.IsEligible(Fixtures.Member(), unpaid));
        Assert.True(Eligibility.IsEligible(Fixtures.Member(m => m with { Groups = [Group.Volunteer] }), unpaid));
        Assert.True(Eligibility.IsEligible(Fixtures.Member(m => m with { Plan = MembershipId.Volunteer }), unpaid));
    }

    [Fact]
    public void Volunteer_plan_never_gets_paid_roles()
    {
        var volunteer = Fixtures.Member(m => m with { Plan = MembershipId.Volunteer, Groups = [Group.Volunteer] });

        Assert.False(Eligibility.IsEligible(volunteer, Fixtures.Opening()));
    }

    [Fact]
    public void Reachability()
    {
        var ottawa = Fixtures.Member(m => m with { Location = Location.Ottawa });
        var onSiteToronto = Fixtures.Opening();

        Assert.False(Eligibility.IsEligible(ottawa, onSiteToronto));
        Assert.True(Eligibility.IsEligible(Fixtures.Member(m => m with { Location = Location.Ottawa, AnyLocation = true }), onSiteToronto));
        Assert.True(Eligibility.IsEligible(ottawa, Fixtures.Opening(o => o with { Workplace = Workplace.Remote })));
    }

    [Fact]
    public void Eligible_but_for_credentials_only_when_certs_missing()
    {
        var needs = NeedsFoodHandler();

        Assert.True(Eligibility.EligibleButForCredentials(Fixtures.Member(), needs));
        Assert.False(Eligibility.IsEligible(Fixtures.Member(), needs));
        Assert.False(Eligibility.EligibleButForCredentials(Holding(FoodHandler), needs));
        Assert.True(Eligibility.IsEligible(Holding(FoodHandler), needs));
        // Paused: certificates missing too, but other rules fail, so no hint is offered.
        Assert.False(Eligibility.EligibleButForCredentials(Fixtures.Member(m => m with { Status = MemberStatus.Paused }), needs));
        Assert.False(Eligibility.EligibleButForCredentials(Fixtures.Member(), Fixtures.Opening()));
    }
}
