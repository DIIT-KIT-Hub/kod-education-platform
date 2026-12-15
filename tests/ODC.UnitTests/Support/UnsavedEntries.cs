using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;

namespace ODC.UnitTests.Support;

/// <summary>
/// What a recording audit logger keeps of the entries no save has written yet, so its <c>Discard</c> takes back only those
/// (like the real <c>PendingAudit</c>): an entry counts as saved once a watched database of its trail saved.
/// </summary>
/// <typeparam name="T">The recorded entry.</typeparam>
/// <param name="entries">The entries the test reads.</param>
internal sealed class UnsavedEntries<T>(List<T> entries)
    where T : notnull
{
    /// <summary>
    /// The entries not saved yet, with their trails.
    /// </summary>
    private readonly List<(T Entry, AuditTrail Trail)> _unsaved = [];

    /// <summary>
    /// The databases whose saves are watched.
    /// </summary>
    private readonly HashSet<DbContext> _watched = [];

    /// <summary>
    /// Records an entry waiting for the next save of its trail.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="trail">Its trail.</param>
    public void Add(T entry, AuditTrail trail)
    {
        // Requests of their own may run at the same moment (review R7-Y01).
        lock (entries)
        {
            entries.Add(entry);
            _unsaved.Add((entry, trail));
        }
    }

    /// <summary>
    /// Watches the saves of databases.
    /// </summary>
    /// <param name="contexts">The databases (a missing one is left out).</param>
    public void Watch(params DbContext?[] contexts)
    {
        foreach (var context in contexts.OfType<DbContext>())
        {
            lock (entries)
            {
                if (!_watched.Add(context))
                {
                    continue;
                }
            }

            var trail = context is OrganizationDbContext ? AuditTrail.Organization : AuditTrail.Platform;
            context.SavedChanges += (_, _) => Saved(trail);
        }
    }

    /// <summary>
    /// Takes the entries not saved yet out of the recorded ones.
    /// </summary>
    public void Discard()
    {
        lock (entries)
        {
            foreach (var (entry, _) in _unsaved)
            {
                var index = entries.LastIndexOf(entry);
                if (index >= 0)
                {
                    entries.RemoveAt(index);
                }
            }

            _unsaved.Clear();
        }
    }

    /// <summary>
    /// A database saved: the entries of its trail are written.
    /// </summary>
    /// <param name="trail">The trail of the database.</param>
    private void Saved(AuditTrail trail)
    {
        lock (entries)
        {
            _unsaved.RemoveAll(e => e.Trail == trail || e.Trail == AuditTrail.Either);
        }
    }
}
