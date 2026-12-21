using JobRotator.Api.Domain;

namespace JobRotator.Tests.Infrastructure;

/// <summary>
/// Deterministic builders. Defaults give an eligible member/opening pair; pass an override to change
/// anything, e.g. <c>Fixtures.Member(m => m with { Status = MemberStatus.Paused })</c>.
/// </summary>
public static class Fixtures
{
    /// <summary>Fixed "today" so tests never read the clock.</summary>
    public static readonly DateOnly Today = new(2026, 12, 17);

    public static readonly DateTimeOffset Now = new(2026, 12, 17, 15, 0, 0, TimeSpan.Zero);

    public static Guid Id(int n) => new($"00000000-0000-0000-0000-{n:D12}");

    public static Member Member(Func<Member, Member>? with = null)
    {
        var member = new Member(
            Id: Id(1),
            Name: "Ada Member",
            Email: "ada@example.test",
            Phone: "416-555-0100",
            Location: Location.Toronto,
            AnyLocation: false,
            Headline: "Line cook",
            About: "Ready for cover shifts.",
            Skills: [new Skill(Category.Culinary, "Line cook", 5)],
            Credentials: [],
            Kinds: [WorkKind.Cover],
            Hours: Hours.Either,
            AvailableFrom: Today,
            Groups: [],
            ReferredBy: "",
            Plan: MembershipId.Standard,
            Status: MemberStatus.Available,
            Joined: Now.AddDays(-30),
            LastPlaced: null,
            Placements: [],
            Agreement: new SignedAgreement(1, "Ada Member", Now.AddDays(-30)),
            PhoneVerifiedAt: Now.AddDays(-30));
        return with?.Invoke(member) ?? member;
    }

    public static Opening Opening(Func<Opening, Opening>? with = null)
    {
        var opening = new Opening(
            Id: Id(100),
            EmployerId: Id(200),
            Title: "Line cook cover",
            Field: Category.Culinary,
            Kind: WorkKind.Cover,
            CoverReason: CoverReason.SickDay,
            Location: Location.Toronto,
            Workplace: Workplace.OnSite,
            Hours: OpeningHours.Full,
            Start: Today.AddDays(7),
            End: Today.AddDays(8),
            Pay: new Pay(2000, PayPeriod.Hour),
            Summary: "Cover a sick day.",
            Requirements: [],
            RequiredCredentials: [],
            Spots: 1,
            Status: OpeningStatus.Open,
            Posted: Now,
            Origin: Origin.Posted,
            Queue: []);
        return with?.Invoke(opening) ?? opening;
    }

    public static Credential Credential(string name, DateOnly? expires = null, Func<Credential, Credential>? with = null)
    {
        var credential = new Credential(
            Id: Id(300),
            Kind: CredentialKind.Certificate,
            Name: name,
            Issuer: "Test Issuer",
            Year: "2025",
            Expires: expires,
            Verified: true,
            Proof: null);
        return with?.Invoke(credential) ?? credential;
    }

    public static QueueEntry QueueEntry(Guid memberId, Func<QueueEntry, QueueEntry>? with = null)
    {
        var entry = new QueueEntry(
            MemberId: memberId,
            Tier: 0,
            SameCity: true,
            State: QueueState.Waiting,
            OfferedAt: null,
            RespondBy: null,
            RespondedAt: null);
        return with?.Invoke(entry) ?? entry;
    }
}
