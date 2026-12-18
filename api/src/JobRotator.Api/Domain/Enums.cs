using System.Text.Json.Serialization;

namespace JobRotator.Api.Domain;

// Wire names are the exact strings in src/lib/platform/types.ts and src/data/jobs.ts.

public enum Role
{
    [JsonStringEnumMemberName("member")] Member,
    [JsonStringEnumMemberName("employer")] Employer,
    [JsonStringEnumMemberName("admin")] Admin,
}

public enum Category
{
    [JsonStringEnumMemberName("Tech")] Tech,
    [JsonStringEnumMemberName("Finance")] Finance,
    [JsonStringEnumMemberName("Culinary")] Culinary,
    [JsonStringEnumMemberName("Hospitality")] Hospitality,
    [JsonStringEnumMemberName("Healthcare")] Healthcare,
    [JsonStringEnumMemberName("Administrative")] Administrative,
    [JsonStringEnumMemberName("Construction")] Construction,
    [JsonStringEnumMemberName("Customer Service")] CustomerService,
}

public enum Location
{
    [JsonStringEnumMemberName("Toronto")] Toronto,
    [JsonStringEnumMemberName("Ottawa")] Ottawa,
    [JsonStringEnumMemberName("Mississauga")] Mississauga,
    [JsonStringEnumMemberName("Hamilton")] Hamilton,
    [JsonStringEnumMemberName("Kitchener-Waterloo")] KitchenerWaterloo,
    [JsonStringEnumMemberName("London")] London,
    [JsonStringEnumMemberName("Remote")] Remote,
}

public enum PayPeriod
{
    [JsonStringEnumMemberName("hour")] Hour,
    [JsonStringEnumMemberName("shift")] Shift,
    [JsonStringEnumMemberName("day")] Day,
    [JsonStringEnumMemberName("week")] Week,
    [JsonStringEnumMemberName("month")] Month,
    [JsonStringEnumMemberName("year")] Year,
    [JsonStringEnumMemberName("placement")] Placement,
}

public enum WorkKind
{
    [JsonStringEnumMemberName("cover")] Cover,
    [JsonStringEnumMemberName("temporary")] Temporary,
    [JsonStringEnumMemberName("contract")] Contract,
    [JsonStringEnumMemberName("permanent")] Permanent,
}

public enum Group
{
    [JsonStringEnumMemberName("student")] Student,
    [JsonStringEnumMemberName("senior")] Senior,
    [JsonStringEnumMemberName("volunteer")] Volunteer,
    [JsonStringEnumMemberName("fair-chance")] FairChance,
}

public enum CredentialKind
{
    [JsonStringEnumMemberName("degree")] Degree,
    [JsonStringEnumMemberName("diploma")] Diploma,
    [JsonStringEnumMemberName("certificate")] Certificate,
    [JsonStringEnumMemberName("licence")] Licence,
}

/// <summary>What a member is open to.</summary>
public enum Hours
{
    [JsonStringEnumMemberName("full")] Full,
    [JsonStringEnumMemberName("part")] Part,
    [JsonStringEnumMemberName("either")] Either,
}

/// <summary>What an opening needs.</summary>
public enum OpeningHours
{
    [JsonStringEnumMemberName("full")] Full,
    [JsonStringEnumMemberName("part")] Part,
}

public enum Workplace
{
    [JsonStringEnumMemberName("On-site")] OnSite,
    [JsonStringEnumMemberName("Hybrid")] Hybrid,
    [JsonStringEnumMemberName("Remote")] Remote,
}

public enum CoverReason
{
    [JsonStringEnumMemberName("Sick day")] SickDay,
    [JsonStringEnumMemberName("Vacation")] Vacation,
    [JsonStringEnumMemberName("Family care")] FamilyCare,
    [JsonStringEnumMemberName("Parental leave")] ParentalLeave,
    [JsonStringEnumMemberName("Sabbatical")] Sabbatical,
    [JsonStringEnumMemberName("Bereavement")] Bereavement,
    [JsonStringEnumMemberName("Other")] Other,
}

public enum MemberStatus
{
    [JsonStringEnumMemberName("available")] Available,
    [JsonStringEnumMemberName("placed")] Placed,
    [JsonStringEnumMemberName("paused")] Paused,
    [JsonStringEnumMemberName("hired")] Hired,
}

public enum OpeningStatus
{
    [JsonStringEnumMemberName("open")] Open,
    [JsonStringEnumMemberName("filled")] Filled,
    [JsonStringEnumMemberName("paused")] Paused,
    [JsonStringEnumMemberName("closed")] Closed,
}

public enum QueueState
{
    [JsonStringEnumMemberName("waiting")] Waiting,
    [JsonStringEnumMemberName("offered")] Offered,
    [JsonStringEnumMemberName("accepted")] Accepted,
    [JsonStringEnumMemberName("declined")] Declined,
    [JsonStringEnumMemberName("expired")] Expired,
}

public enum BuyoutStatus
{
    [JsonStringEnumMemberName("offered")] Offered,
    [JsonStringEnumMemberName("accepted")] Accepted,
    [JsonStringEnumMemberName("declined")] Declined,
    [JsonStringEnumMemberName("paid")] Paid,
}

public enum MembershipId
{
    [JsonStringEnumMemberName("student")] Student,
    [JsonStringEnumMemberName("standard")] Standard,
    [JsonStringEnumMemberName("senior")] Senior,
    [JsonStringEnumMemberName("volunteer")] Volunteer,
}

/// <summary>"posted" openings were added through the site; "seed" ones are the starter data.</summary>
public enum Origin
{
    [JsonStringEnumMemberName("seed")] Seed,
    [JsonStringEnumMemberName("posted")] Posted,
}
