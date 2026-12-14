using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// The audit entries of the current request waiting for the next save of the database of their trail (scoped), and what
/// the saves of either database changed while they waited (the record of the entry written next).
/// </summary>
internal sealed class PendingAudit
{
    /// <summary>
    /// The waiting entries with their trails.
    /// </summary>
    private readonly List<(AuditEntry Entry, AuditTrail Trail)> _entries = [];

    /// <summary>
    /// The changes of the saves since an entry started waiting.
    /// </summary>
    private List<AuditChange> _changes = [];

    /// <summary>
    /// Gets the name of the command under way in this scope (the outermost), or <see langword="null"/> outside a
    /// command: while it runs, a save that changes data and finds no waiting entry still leaves one.
    /// </summary>
    public string? Command { get; private set; }

    /// <summary>
    /// Gets or sets the entry the command wrote first: a later save of the command continues its action.
    /// </summary>
    public AuditEntry? Written { get; set; }

    /// <summary>
    /// Gets a value indicating whether an entry waits for a save.
    /// </summary>
    public bool HasEntries => _entries.Count > 0;

    /// <summary>
    /// Gets a value indicating whether the scope is a reaction to an integration event: its entries name no person
    /// (the system acted) and no address.
    /// </summary>
    public bool IsReaction { get; private set; }

    /// <summary>
    /// Adds an entry.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="trail">Its trail.</param>
    public void Add(AuditEntry entry, AuditTrail trail = AuditTrail.Either) => _entries.Add((entry, trail));

    /// <summary>
    /// Takes the entries a save of this trail writes.
    /// </summary>
    /// <param name="trail">The trail of the database being saved.</param>
    /// <returns>The entries with their trails (removed from the waiting list).</returns>
    public List<(AuditEntry Entry, AuditTrail Trail)> TakeFor(AuditTrail trail)
    {
        var taken = _entries.Where(e => e.Trail == trail || e.Trail == AuditTrail.Either).ToList();
        _entries.RemoveAll(e => e.Trail == trail || e.Trail == AuditTrail.Either);
        return taken;
    }

    /// <summary>
    /// Puts back what a save that failed took (review R1-Y04): its entries wait again, in front of the others, and the
    /// changes collected before it are the record of the entry written next again. A save made again after a lost race
    /// (<c>AccountSaves</c>) then writes each entry once, instead of the entries of the failed save still added in the
    /// change tracker and a second one of its own.
    /// </summary>
    /// <param name="entries">The entries the failed save took, with their trails.</param>
    /// <param name="changes">The changes collected before the failed save.</param>
    public void Return(IReadOnlyCollection<(AuditEntry Entry, AuditTrail Trail)> entries, IReadOnlyCollection<AuditChange> changes)
    {
        _entries.InsertRange(0, entries);
        _changes.InsertRange(0, changes);
    }

    /// <summary>
    /// Remembers what a save of either database changes while an entry waits.
    /// </summary>
    /// <param name="changes">The changes of the save.</param>
    public void Collect(IEnumerable<AuditChange> changes) => _changes.AddRange(changes);

    /// <summary>
    /// Takes the changes collected so far.
    /// </summary>
    /// <returns>The changes, oldest first.</returns>
    public List<AuditChange> TakeChanges()
    {
        var taken = _changes;
        _changes = [];
        return taken;
    }

    /// <summary>
    /// Starts the audit scope of a command.
    /// </summary>
    /// <param name="command">The name of the command.</param>
    public void Begin(string command)
    {
        Command = command;
        Written = null;
        IsReaction = false;
    }

    /// <summary>
    /// Starts the audit scope of a reaction to an integration event (its scope of its own, as the system): every save
    /// that changes data is audited like a command's, without a person and naming the event and the reaction.
    /// </summary>
    /// <param name="reaction">The event's name and the reaction's class.</param>
    public void BeginReaction(string reaction)
    {
        Begin(reaction);
        IsReaction = true;
    }

    /// <summary>
    /// Ends the audit scope of the command.
    /// </summary>
    public void End()
    {
        Command = null;
        Written = null;
        IsReaction = false;
    }

    /// <summary>
    /// Forgets the changes of a save that failed.
    /// </summary>
    /// <param name="changes">The changes that save added.</param>
    public void Forget(IReadOnlyCollection<AuditChange> changes) => _changes.RemoveAll(changes.Contains);
}
