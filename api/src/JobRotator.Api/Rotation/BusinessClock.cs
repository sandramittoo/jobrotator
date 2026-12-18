namespace JobRotator.Api.Rotation;

/// <summary>
/// The business day is in Toronto, whatever the server's clock says (Railway runs in UTC).
/// The browser demo read "08:00" in the visitor's own timezone; the server must not.
/// </summary>
public static class BusinessClock
{
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Toronto");

    /// <summary>08:00 Toronto time on the given date, with the offset that applies on that date.</summary>
    public static DateTimeOffset StartOfWork(DateOnly date)
    {
        var local = date.ToDateTime(new TimeOnly(8, 0), DateTimeKind.Unspecified);
        return new DateTimeOffset(local, Zone.GetUtcOffset(local));
    }

    /// <summary>The calendar date in Toronto at the given moment.</summary>
    public static DateOnly Today(DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Zone).DateTime);
}
