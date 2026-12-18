using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;

namespace JobRotator.Api.Services;

public static class AuditTrail
{
    /// <summary>
    /// Adds an audit row to the context; it is written by the caller's next <c>SaveChangesAsync</c>, so a change and its
    /// record can commit together. <paramref name="target"/> is the id of what was touched, with the new value after a colon.
    /// </summary>
    public static void Record(this AppDbContext db, TimeProvider time, string actorClerkId, string action, string target) =>
        db.AuditLog.Add(new AuditLogEntity { Id = Guid.NewGuid(), ActorClerkId = actorClerkId, Action = action, Target = target, At = time.GetUtcNow() });
}
