using System.Text.Json;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using Microsoft.EntityFrameworkCore;

namespace JobRotator.Api.Commands;

/// <summary>What <c>scripts/export-seed.ts</c> writes: the sample people, companies, openings and buyouts. Money is in cents.</summary>
public sealed record SeedFile(
    IReadOnlyList<Member> Members, IReadOnlyList<Employer> Employers, IReadOnlyList<Opening> Openings, IReadOnlyList<Buyout> Buyouts);

/// <summary>
/// <c>seed &lt;file&gt;</c>: fills a staging database with the demo's sample data, then builds every line.
/// Safe to run again: a row whose id is already there is left exactly as it is, so nothing is duplicated or overwritten.
/// It refuses to run in production, and it never emails anyone (the offers it makes go to invented people).
/// </summary>
public static class Seed
{
    public const string Production = "production";

    /// <summary>Returns the process exit code: 0 when the sample data is in place, 1 with a message otherwise.</summary>
    public static async Task<int> RunAsync(IServiceProvider services, string[] args, TextWriter output, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var environment = scope.ServiceProvider.GetRequiredService<IConfiguration>()["RAILWAY_ENVIRONMENT_NAME"];
        if (string.Equals(environment?.Trim(), Production, StringComparison.OrdinalIgnoreCase))
        {
            await output.WriteLineAsync("seed refuses to run in production. Nothing was written.");
            return 1;
        }

        if (args is not [_, { Length: > 0 } path])
        {
            await output.WriteLineAsync("Usage: seed <file>   (make the file with: npx tsx scripts/export-seed.ts > seed.json)");
            return 1;
        }

        SeedFile? file;
        try
        {
            file = JsonSerializer.Deserialize<SeedFile>(await File.ReadAllTextAsync(path, ct), Json.Options);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            await output.WriteLineAsync($"seed could not read {path}: {ex.Message}");
            return 1;
        }
        if (file is null)
        {
            await output.WriteLineAsync($"seed: {path} is empty.");
            return 1;
        }

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var added = await InsertAsync(db, file, ct);

        // The lines are built from the members and openings now in the database. The offers this makes are not emailed.
        var offers = await scope.ServiceProvider.GetRequiredService<RotationEngine>().RerunAsync(ct);

        await output.WriteLineAsync(
            $"Seeded {added.Members} members, {added.Employers} employers, {added.Openings} openings and {added.Buyouts} buyouts " +
            $"({offers.Count} offers made, none emailed). Rows already there were left alone.");
        return 0;
    }

    private static async Task<(int Members, int Employers, int Openings, int Buyouts)> InsertAsync(AppDbContext db, SeedFile file, CancellationToken ct)
    {
        var employerIds = await ExistingAsync(db.Employers.Select(e => e.Id), file.Employers.Select(e => e.Id), ct);
        var memberIds = await ExistingAsync(db.Members.Select(m => m.Id), file.Members.Select(m => m.Id), ct);
        var openingIds = await ExistingAsync(db.Openings.Select(o => o.Id), file.Openings.Select(o => o.Id), ct);
        var buyoutIds = await ExistingAsync(db.Buyouts.Select(b => b.Id), file.Buyouts.Select(b => b.Id), ct);
        // An opening a placement points at may be one of the sample's own or already there; anything else is history with no opening.
        var knownOpenings = new HashSet<Guid>(openingIds.Concat(file.Openings.Select(o => o.Id)));

        var counts = (Members: 0, Employers: 0, Openings: 0, Buyouts: 0);
        foreach (var e in file.Employers.Where(e => !employerIds.Contains(e.Id)))
        {
            db.Employers.Add(new EmployerEntity { Id = e.Id, Name = e.Name, Contact = e.Contact, Email = e.Email, Location = e.Location, Joined = e.Joined });
            counts.Employers++;
        }
        foreach (var o in file.Openings.Where(o => !openingIds.Contains(o.Id)))
        {
            db.Openings.Add(Mapping.ToEntity(o));
            foreach (var d in o.Decisions ?? [])
                db.LineDecisions.Add(new LineDecisionEntity { OpeningId = o.Id, MemberId = d.MemberId, Accepted = d.Accepted, At = d.At });
            counts.Openings++;
        }
        foreach (var m in file.Members.Where(m => !memberIds.Contains(m.Id)))
        {
            db.Members.Add(ToEntity(m, knownOpenings));
            // Nobody joins a line before signing, so the sample people come with the signature the sample gives them.
            if (m.Agreement is { } signed)
                db.AgreementSignatures.Add(new AgreementSignatureEntity
                {
                    Id = Guid.NewGuid(), MemberId = m.Id, Version = signed.Version, SignedName = signed.SignedName, SignedAt = signed.SignedAt,
                });
            counts.Members++;
        }
        foreach (var b in file.Buyouts.Where(b => !buyoutIds.Contains(b.Id)))
        {
            db.Buyouts.Add(new BuyoutEntity
            {
                Id = b.Id,
                MemberId = b.MemberId,
                EmployerId = b.EmployerId,
                OpeningId = b.OpeningId,
                Role = b.Role,
                AmountCents = b.Amount,
                Message = b.Message,
                Status = b.Status,
                CreatedAt = b.CreatedAt,
                RespondedAt = b.RespondedAt,
                PaidAt = b.PaidAt,
            });
            counts.Buyouts++;
        }

        // One transaction: a failure (an email another account already uses, say) leaves the database as it was.
        await db.SaveChangesAsync(ct);
        return counts;
    }

    private static MemberEntity ToEntity(Member m, HashSet<Guid> knownOpenings) => new()
    {
        Id = m.Id,
        Name = m.Name,
        Email = m.Email,
        Phone = m.Phone,
        Location = m.Location,
        AnyLocation = m.AnyLocation,
        Headline = m.Headline,
        About = m.About,
        Kinds = [.. m.Kinds],
        Hours = m.Hours,
        AvailableFrom = m.AvailableFrom,
        Groups = [.. m.Groups],
        ReferredBy = m.ReferredBy,
        Plan = m.Plan,
        Status = m.Status,
        Joined = m.Joined,
        LastPlaced = m.LastPlaced,
        AgreementVersion = m.Agreement?.Version,
        AgreementName = m.Agreement?.SignedName,
        AgreementSignedAt = m.Agreement?.SignedAt,
        Skills = [.. m.Skills.Select((s, rank) => new MemberSkillEntity { MemberId = m.Id, Rank = rank, Field = s.Field, Title = s.Title, Years = s.Years })],
        // The sample's proof files do not exist, so no credential carries one.
        Credentials = [.. m.Credentials.Select(c => new CredentialEntity
        {
            Id = c.Id, MemberId = m.Id, Kind = c.Kind, Name = c.Name, Issuer = c.Issuer, Year = c.Year, Expires = c.Expires, Verified = c.Verified,
        })],
        Placements = [.. m.Placements.Select(p => new PlacementEntity
        {
            Id = p.Id, MemberId = m.Id, OpeningId = knownOpenings.Contains(p.OpeningId) ? p.OpeningId : null, Title = p.Title, EmployerName = p.Employer,
            Start = p.Start, End = p.End, Reference = p.Reference, Hired = p.Hired,
        })],
    };

    private static async Task<HashSet<Guid>> ExistingAsync(IQueryable<Guid> table, IEnumerable<Guid> wanted, CancellationToken ct)
    {
        var ids = wanted.ToArray();
        return [.. await table.Where(id => ids.Contains(id)).ToListAsync(ct)];
    }
}
