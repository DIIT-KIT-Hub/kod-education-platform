using Microsoft.EntityFrameworkCore;

namespace ODC.Platform.Infrastructure.Persistence.Contexts;

/// <summary>
/// Holds a limit on a number of rows under parallel requests: whoever is about to count them and to add one takes the lock
/// of the limit first, so the next request counts only once the row of the one before is committed. Without it several
/// requests count the same rows below the limit and pass it together.
/// </summary>
public static class CountLimits
{
    /// <summary>
    /// Takes the lock of a limit until the open transaction ends; the count and the save belong into that transaction, after
    /// the lock. The lock is of one database, so it is taken where the counted rows are.
    /// </summary>
    /// <param name="db">The database of the counted rows, with an open transaction.</param>
    /// <param name="name">The name of the limit, the same wherever such rows are added.</param>
    /// <param name="owner">Whose rows are counted, or <see langword="null"/> for a limit of the whole database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">No transaction is open: the lock would end with its own statement and hold
    /// nothing.</exception>
    public static Task LockAsync(DbContext db, string name, Guid? owner, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The lock of a limit holds only within a transaction; open one before the count.");
        }

        var key = owner is { } id ? $"{name}:{id}" : name;
        return db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
    }
}
