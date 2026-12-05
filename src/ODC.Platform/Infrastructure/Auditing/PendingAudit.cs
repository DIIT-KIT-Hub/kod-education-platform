using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// The audit entries of the current request waiting for the next save of the database of their trail (scoped).
/// </summary>
internal sealed class PendingAudit
{
    /// <summary>
    /// The waiting entries with their trails.
    /// </summary>
    private readonly List<(AuditEntry Entry, AuditTrail Trail)> _entries = [];

    /// <summary>
    /// Adds an entry.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="trail">Its trail.</param>
    public void Add(AuditEntry entry, AuditTrail trail = AuditTrail.Either) => _entries.Add((entry, trail));

    /// <summary>
    /// Takes the waiting entries a database saves: those of its trail and those of either.
    /// </summary>
    /// <param name="trail">The trail of the database that saves (<see cref="AuditTrail.Organization"/> or
    /// <see cref="AuditTrail.Platform"/>).</param>
    /// <returns>The entries.</returns>
    public List<AuditEntry> TakeFor(AuditTrail trail)
    {
        var taken = _entries.Where(e => e.Trail == trail || e.Trail == AuditTrail.Either).Select(static e => e.Entry).ToList();
        _entries.RemoveAll(e => e.Trail == trail || e.Trail == AuditTrail.Either);
        return taken;
    }
}
