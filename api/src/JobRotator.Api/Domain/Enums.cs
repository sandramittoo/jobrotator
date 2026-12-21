using System.Text.Json.Serialization;
using NpgsqlTypes;

namespace JobRotator.Api.Domain;

// Wire names are the exact strings in src/lib/platform/types.ts and src/data/jobs.ts.

public enum Role
{
    [JsonStringEnumMemberName("member"), PgName("member")] Member,
    [JsonStringEnumMemberName("employer"), PgName("employer")] Employer,
    [JsonStringEnumMemberName("admin"), PgName("admin")] Admin,
}

public enum Category
{
    [JsonStringEnumMemberName("Tech"), PgName("Tech")] Tech,
    [JsonStringEnumMemberName("Finance"), PgName("Finance")] Finance,
    [JsonStringEnumMemberName("Culinary"), PgName("Culinary")] Culinary,
    [JsonStringEnumMemberName("Hospitality"), PgName("Hospitality")] Hospitality,
    [JsonStringEnumMemberName("Healthcare"), PgName("Healthcare")] Healthcare,
    [JsonStringEnumMemberName("Administrative"), PgName("Administrative")] Administrative,
    [JsonStringEnumMemberName("Construction"), PgName("Construction")] Construction,
    [JsonStringEnumMemberName("Customer Service"), PgName("Customer Service")] CustomerService,
}

public enum Location
{
    [JsonStringEnumMemberName("Toronto"), PgName("Toronto")] Toronto,
    [JsonStringEnumMemberName("Ottawa"), PgName("Ottawa")] Ottawa,
    [JsonStringEnumMemberName("Mississauga"), PgName("Mississauga")] Mississauga,
    [JsonStringEnumMemberName("Hamilton"), PgName("Hamilton")] Hamilton,
    [JsonStringEnumMemberName("Kitchener-Waterloo"), PgName("Kitchener-Waterloo")] KitchenerWaterloo,
    [JsonStringEnumMemberName("London"), PgName("London")] London,
    [JsonStringEnumMemberName("Remote"), PgName("Remote")] Remote,
}

public enum PayPeriod
{
    [JsonStringEnumMemberName("hour"), PgName("hour")] Hour,
    [JsonStringEnumMemberName("shift"), PgName("shift")] Shift,
    [JsonStringEnumMemberName("day"), PgName("day")] Day,
    [JsonStringEnumMemberName("week"), PgName("week")] Week,
    [JsonStringEnumMemberName("month"), PgName("month")] Month,
    [JsonStringEnumMemberName("year"), PgName("year")] Year,
    [JsonStringEnumMemberName("placement"), PgName("placement")] Placement,
}

public enum WorkKind
{
    [JsonStringEnumMemberName("cover"), PgName("cover")] Cover,
    [JsonStringEnumMemberName("temporary"), PgName("temporary")] Temporary,
    [JsonStringEnumMemberName("contract"), PgName("contract")] Contract,
    [JsonStringEnumMemberName("permanent"), PgName("permanent")] Permanent,
}

/// <summary>The job board's job type, as the site's <c>JobType</c> in src/data/jobs.ts.</summary>
public enum JobType
{
    [JsonStringEnumMemberName("Full-time"), PgName("Full-time")] FullTime,
    [JsonStringEnumMemberName("Part-time"), PgName("Part-time")] PartTime,
    [JsonStringEnumMemberName("Contract"), PgName("Contract")] Contract,
    [JsonStringEnumMemberName("Rotational"), PgName("Rotational")] Rotational,
}

public enum Group
{
    [JsonStringEnumMemberName("student"), PgName("student")] Student,
    [JsonStringEnumMemberName("senior"), PgName("senior")] Senior,
    [JsonStringEnumMemberName("volunteer"), PgName("volunteer")] Volunteer,
    [JsonStringEnumMemberName("fair-chance"), PgName("fair-chance")] FairChance,
}

public enum CredentialKind
{
    [JsonStringEnumMemberName("degree"), PgName("degree")] Degree,
    [JsonStringEnumMemberName("diploma"), PgName("diploma")] Diploma,
    [JsonStringEnumMemberName("certificate"), PgName("certificate")] Certificate,
    [JsonStringEnumMemberName("licence"), PgName("licence")] Licence,
}

/// <summary>What a member is open to.</summary>
public enum Hours
{
    [JsonStringEnumMemberName("full"), PgName("full")] Full,
    [JsonStringEnumMemberName("part"), PgName("part")] Part,
    [JsonStringEnumMemberName("either"), PgName("either")] Either,
}

/// <summary>What an opening needs.</summary>
public enum OpeningHours
{
    [JsonStringEnumMemberName("full"), PgName("full")] Full,
    [JsonStringEnumMemberName("part"), PgName("part")] Part,
}

public enum Workplace
{
    [JsonStringEnumMemberName("On-site"), PgName("On-site")] OnSite,
    [JsonStringEnumMemberName("Hybrid"), PgName("Hybrid")] Hybrid,
    [JsonStringEnumMemberName("Remote"), PgName("Remote")] Remote,
}

public enum CoverReason
{
    [JsonStringEnumMemberName("Sick day"), PgName("Sick day")] SickDay,
    [JsonStringEnumMemberName("Vacation"), PgName("Vacation")] Vacation,
    [JsonStringEnumMemberName("Family care"), PgName("Family care")] FamilyCare,
    [JsonStringEnumMemberName("Parental leave"), PgName("Parental leave")] ParentalLeave,
    [JsonStringEnumMemberName("Sabbatical"), PgName("Sabbatical")] Sabbatical,
    [JsonStringEnumMemberName("Bereavement"), PgName("Bereavement")] Bereavement,
    [JsonStringEnumMemberName("Other"), PgName("Other")] Other,
}

public enum MemberStatus
{
    [JsonStringEnumMemberName("available"), PgName("available")] Available,
    [JsonStringEnumMemberName("placed"), PgName("placed")] Placed,
    [JsonStringEnumMemberName("paused"), PgName("paused")] Paused,
    [JsonStringEnumMemberName("hired"), PgName("hired")] Hired,
}

public enum OpeningStatus
{
    [JsonStringEnumMemberName("open"), PgName("open")] Open,
    [JsonStringEnumMemberName("filled"), PgName("filled")] Filled,
    [JsonStringEnumMemberName("paused"), PgName("paused")] Paused,
    [JsonStringEnumMemberName("closed"), PgName("closed")] Closed,
}

public enum QueueState
{
    [JsonStringEnumMemberName("waiting"), PgName("waiting")] Waiting,
    [JsonStringEnumMemberName("offered"), PgName("offered")] Offered,
    [JsonStringEnumMemberName("accepted"), PgName("accepted")] Accepted,
    [JsonStringEnumMemberName("declined"), PgName("declined")] Declined,
    [JsonStringEnumMemberName("expired"), PgName("expired")] Expired,
    /// <summary>The company passed on this person, with a reason that admins can read.</summary>
    [JsonStringEnumMemberName("skipped"), PgName("skipped")] Skipped,
}

public enum BuyoutStatus
{
    [JsonStringEnumMemberName("offered"), PgName("offered")] Offered,
    [JsonStringEnumMemberName("accepted"), PgName("accepted")] Accepted,
    [JsonStringEnumMemberName("declined"), PgName("declined")] Declined,
    [JsonStringEnumMemberName("paid"), PgName("paid")] Paid,
}

public enum MembershipId
{
    [JsonStringEnumMemberName("student"), PgName("student")] Student,
    [JsonStringEnumMemberName("standard"), PgName("standard")] Standard,
    [JsonStringEnumMemberName("senior"), PgName("senior")] Senior,
    [JsonStringEnumMemberName("volunteer"), PgName("volunteer")] Volunteer,
}

/// <summary>"posted" openings were added through the site; "seed" ones are the starter data.</summary>
public enum Origin
{
    [JsonStringEnumMemberName("seed"), PgName("seed")] Seed,
    [JsonStringEnumMemberName("posted"), PgName("posted")] Posted,
}
