using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;

namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// Writes the audit trail. <see cref="Add"/> keeps the entry until the request saves its changes: the database that
/// saves next takes it (<see cref="PendingAuditInterceptor"/>), so an organization's action is audited in the
/// organization's database together with the change, and an account or catalog change in the master database. A request
/// that saves both names the trail (<see cref="AuditTrail"/>): its entry waits for the save of that database.
/// <see cref="WriteAsync"/> (sign-in events) writes to the master database at once. Every entry carries the trace
/// identifier of the request (or of the reaction, which continues the request's trace) and the client's user agent.
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="pending">The entries waiting for the next save.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AuditLogger(MasterDbContext master, PendingAudit pending, ICurrentUser currentUser, TimeProvider timeProvider) : IAuditLogger
{
    /// <inheritdoc />
    public void Add(string action, string? entityType = null, string? entityId = null, string? details = null, AuditTrail trail = AuditTrail.Either)
        => pending.Add(
            new AuditEntry(
                timeProvider.GetUtcNow(),
                action,
                pending.IsReaction ? null : currentUser.Id,
                pending.IsReaction ? null : currentUser.DisplayName,
                entityType,
                entityId,
                details,
                pending.IsReaction ? null : currentUser.IpAddress,
                OdcTelemetry.CurrentTraceId(),
                pending.IsReaction ? null : currentUser.UserAgent),
            trail);

    /// <inheritdoc />
    public void AddFor(string action, Guid userId, string? userName, string? details = null)
        => pending.Add(
            new AuditEntry(timeProvider.GetUtcNow(), action, userId, userName, null, userId.ToString(), details, currentUser.IpAddress, OdcTelemetry.CurrentTraceId(), currentUser.UserAgent),
            AuditTrail.Platform);

    /// <inheritdoc />
    public void Discard() => pending.Discard();

    /// <inheritdoc />
    public async Task WriteAsync(string action, Guid? userId, string? userName, string? details, CancellationToken cancellationToken)
    {
        var entry = new AuditEntry(timeProvider.GetUtcNow(), action, userId, userName, null, userId?.ToString(), details, currentUser.IpAddress, OdcTelemetry.CurrentTraceId(), currentUser.UserAgent);
        master.AuditEntries.Add(entry);
        try
        {
            await master.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Nobody waits for an entry whose save failed: the caller makes the step again with an entry of its own (a
            // transaction run again, review R2-Z02), or fails, and a later save of the request must not write this one.
            master.Entry(entry).State = EntityState.Detached;
            throw;
        }
    }
}
