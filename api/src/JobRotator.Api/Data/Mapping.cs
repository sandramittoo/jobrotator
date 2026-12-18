using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;

namespace JobRotator.Api.Data;

/// <summary>
/// Entity ⇄ domain record. The only code that knows both shapes: the rotation rules see immutable records,
/// EF sees mutable rows. <c>ToDomain</c> reads a row (with its child collections loaded); <c>Apply</c> writes a
/// record's changes back onto the tracked row so EF updates only what changed.
/// </summary>
public static class Mapping
{
    public static Member ToDomain(MemberEntity e) => new(
        e.Id,
        e.Name,
        e.Email,
        e.Phone,
        e.Location,
        e.AnyLocation,
        e.Headline,
        e.About,
        [.. e.Skills.OrderBy(s => s.Rank).Select(s => new Skill(s.Field, s.Title, s.Years))],
        [.. e.Credentials.OrderBy(c => c.Id).Select(ToDomain)],
        e.Kinds,
        e.Hours,
        e.AvailableFrom,
        e.Groups,
        e.ReferredBy,
        e.Plan,
        e.Status,
        e.Joined,
        e.LastPlaced,
        // Oldest first, so the last item is the current or most recent placement.
        [.. e.Placements.OrderBy(p => p.Start).ThenBy(p => p.Id).Select(ToDomain)]);

    public static Credential ToDomain(CredentialEntity e) => new(
        e.Id,
        e.Kind,
        e.Name,
        e.Issuer,
        e.Year,
        e.Expires,
        e.Verified,
        e.ProofKey is not null && e.UploadedAt is { } uploaded
            ? new ProofMeta(e.ProofName ?? "", e.ProofSize ?? 0, e.ProofType ?? "", uploaded)
            : null);

    public static Employer ToDomain(EmployerEntity e) => new(e.Id, e.Name, e.Contact, e.Email, e.Location, e.Joined);

    public static Placement ToDomain(PlacementEntity e) =>
        new(e.Id, e.OpeningId ?? Guid.Empty, e.Title, e.EmployerName, e.Start, e.End, e.Reference, e.Hired);

    /// <summary>Writes the fields the engine changes (status, last placed, placements) onto the tracked member row.</summary>
    public static void Apply(Member m, MemberEntity e)
    {
        e.Status = m.Status;
        e.LastPlaced = m.LastPlaced;
        var existing = e.Placements.ToDictionary(p => p.Id);
        foreach (var p in m.Placements)
        {
            if (!existing.TryGetValue(p.Id, out var row))
            {
                row = new PlacementEntity { Id = p.Id, MemberId = e.Id };
                e.Placements.Add(row);
            }
            row.OpeningId = p.OpeningId == Guid.Empty ? null : p.OpeningId;
            row.Title = p.Title;
            row.EmployerName = p.Employer;
            row.Start = p.Start;
            row.End = p.End;
            row.Reference = p.Reference;
            row.Hired = p.Hired;
        }
    }

    /// <summary>The opening with its line, in line order (the queue entries must be loaded).</summary>
    public static Opening ToDomain(OpeningEntity e) => new(
        e.Id,
        e.EmployerId,
        e.Title,
        e.Field,
        e.Kind,
        e.CoverReason,
        e.Location,
        e.Workplace,
        e.Hours,
        e.Start,
        e.End,
        e.PayAmount is { } amount && e.PayPeriod is { } period ? new Pay(amount, period) : null,
        e.Summary,
        e.Requirements,
        e.RequiredCredentials,
        e.Spots,
        e.Status,
        e.Posted,
        e.Origin,
        [.. e.QueueEntries.OrderBy(q => q.Position).Select(q => new QueueEntry(
            q.MemberId, CheckTier(q.Tier), q.SameCity, q.State, q.OfferedAt, q.RespondBy, q.RespondedAt))]);

    /// <summary>A new row for a new opening. Its line is written by <see cref="Apply(Opening, OpeningEntity)"/>.</summary>
    public static OpeningEntity ToEntity(Opening o) => new()
    {
        Id = o.Id,
        EmployerId = o.EmployerId,
        Title = o.Title,
        Field = o.Field,
        Kind = o.Kind,
        CoverReason = o.CoverReason,
        Location = o.Location,
        Workplace = o.Workplace,
        Hours = o.Hours,
        Start = o.Start,
        End = o.End,
        PayAmount = o.Pay?.Amount,
        PayPeriod = o.Pay?.Period,
        Summary = o.Summary,
        Requirements = [.. o.Requirements],
        RequiredCredentials = [.. o.RequiredCredentials],
        Spots = o.Spots,
        Status = o.Status,
        Posted = o.Posted,
        Origin = o.Origin,
    };

    /// <summary>
    /// Writes the opening's status and line onto the tracked row: entries are added, updated or removed to
    /// match, and Position is rewritten 0..n-1 in line order.
    /// </summary>
    public static void Apply(Opening o, OpeningEntity e)
    {
        e.Status = o.Status;
        var existing = e.QueueEntries.ToDictionary(q => q.MemberId);
        for (var i = 0; i < o.Queue.Count; i++)
        {
            var q = o.Queue[i];
            if (!existing.Remove(q.MemberId, out var row))
            {
                row = new QueueEntryEntity { OpeningId = e.Id, MemberId = q.MemberId };
                e.QueueEntries.Add(row);
            }
            // A new offer gets its own reminder.
            if (row.OfferedAt != q.OfferedAt) row.RemindedAt = null;
            row.Tier = CheckTier(q.Tier);
            row.SameCity = q.SameCity;
            row.State = q.State;
            row.OfferedAt = q.OfferedAt;
            row.RespondBy = q.RespondBy;
            row.RespondedAt = q.RespondedAt;
            row.Position = i;
        }
        foreach (var gone in existing.Values) e.QueueEntries.Remove(gone);
    }

    public static Buyout ToDomain(BuyoutEntity e) => new(
        e.Id, e.MemberId, e.EmployerId, e.OpeningId, e.Role, e.AmountCents, e.Message, e.Status, e.CreatedAt, e.RespondedAt, e.PaidAt);

    /// <summary>Writes the fields an answer changes onto the tracked buyout row.</summary>
    public static void Apply(Buyout b, BuyoutEntity e)
    {
        e.Status = b.Status;
        e.RespondedAt = b.RespondedAt;
        e.PaidAt = b.PaidAt;
    }

    private static int CheckTier(int tier) => tier is >= 0 and <= 2
        ? tier
        : throw new InvalidOperationException($"Queue entry tier {tier} is outside 0..2.");
}
