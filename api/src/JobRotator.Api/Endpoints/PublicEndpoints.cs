using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Http;
using JobRotator.Api.Rotation;
using Microsoft.EntityFrameworkCore;

namespace JobRotator.Api.Endpoints;

/// <summary>
/// What the job board shows for one opening. Mirrors <c>Job</c> in src/data/jobs.ts; nothing here identifies a member
/// or the employer's contact. Money is integer cents (as everywhere in this API), so the site converts to dollars
/// for display. <c>Posted</c> is the Toronto calendar date.
/// </summary>
public record JobListing(
    Guid Id,
    string Title,
    string Company,
    Location Location,
    Workplace Workplace,
    JobType Type,
    Category Category,
    JobSalary? Salary,
    DateOnly Posted,
    string Summary,
    IReadOnlyList<string> Responsibilities,
    IReadOnlyList<string> Requirements,
    /// <summary>A paid Featured listing that is still running: pinned to the top of the board and shown on the home page.</summary>
    bool Featured = false);

/// <summary>Pay in integer cents. A posted opening has one amount, so min and max are equal.</summary>
public record JobSalary(long MinCents, long MaxCents, PayPeriod Period);

/// <summary>Anonymous reads. Open posted openings only, as the board's own listings.</summary>
public static class PublicEndpoints
{
    /// <summary>The board filters and searches in the browser, so it gets the whole board in one call, capped so the call stays cheap.</summary>
    public const int MaxListings = 200;

    private const string CacheControl = "public, max-age=60";

    public static void MapPublic(this RouteGroupBuilder v1)
    {
        v1.MapGet("/jobs", ListAsync);
        v1.MapGet("/jobs/{id:guid}", GetAsync);
    }

    /// <summary>Featured (until its date passes) first, then newest. One query: the employer name is joined, never fetched per row.</summary>
    private static async Task<IResult> ListAsync(HttpContext http, AppDbContext db, TimeProvider time, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var rows = await Board(db)
            .OrderByDescending(x => x.Opening.FeaturedUntil > now)
            .ThenByDescending(x => x.Opening.Posted)
            .ThenBy(x => x.Opening.Id)
            .Take(MaxListings)
            .ToListAsync(ct);

        http.Response.Headers.CacheControl = CacheControl;
        return Envelope.Ok(new { jobs = rows.Select(x => ToListing(x.Opening, x.Company, now)).ToList() });
    }

    private static async Task<IResult> GetAsync(Guid id, HttpContext http, AppDbContext db, TimeProvider time, CancellationToken ct)
    {
        var row = await Board(db).Where(x => x.Opening.Id == id).FirstOrDefaultAsync(ct)
            ?? throw ApiException.NotFound();

        http.Response.Headers.CacheControl = CacheControl;
        return Envelope.Ok(new { job = ToListing(row.Opening, row.Company, time.GetUtcNow()) });
    }

    private sealed class BoardRow
    {
        public required OpeningEntity Opening { get; init; }
        public required string Company { get; init; }
    }

    /// <summary>Open posted openings with their employer's name, and nothing of the employer but the name.</summary>
    private static IQueryable<BoardRow> Board(AppDbContext db) =>
        from o in db.Openings.AsNoTracking()
        where o.Status == OpeningStatus.Open && o.Origin == Origin.Posted
        join e in db.Employers.AsNoTracking() on o.EmployerId equals e.Id
        select new BoardRow { Opening = o, Company = e.Name };

    /// <summary>The port of <c>openingToJob</c> in src/lib/platform/postedJobs.ts.</summary>
    private static JobListing ToListing(OpeningEntity o, string company, DateTimeOffset now) => new(
        o.Id,
        o.Title,
        company,
        o.Location,
        o.Workplace,
        TypeOf(o),
        o.Field,
        o.PayAmount is { } amount && o.PayPeriod is { } period ? new JobSalary(amount, amount, period) : null,
        BusinessClock.Today(o.Posted),
        o.Summary,
        [],
        [.. o.RequiredCredentials.Select(c => $"{c} (required)"), .. o.Requirements],
        o.FeaturedUntil > now);

    private static JobType TypeOf(OpeningEntity o) => o.Kind switch
    {
        WorkKind.Contract => JobType.Contract,
        WorkKind.Permanent => o.Hours == OpeningHours.Full ? JobType.FullTime : JobType.PartTime,
        _ => JobType.Rotational,
    };
}
