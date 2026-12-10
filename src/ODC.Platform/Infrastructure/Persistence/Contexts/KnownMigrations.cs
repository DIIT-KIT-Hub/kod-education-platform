using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace ODC.Platform.Infrastructure.Persistence.Contexts;

/// <summary>
/// Stops a migration of a database that a newer version of the cabinet already migrated (review R5-N02): after a
/// rollback to an older version its migrations do not know the newest ones applied, and EF Core would go on with a
/// model the schema no longer matches. The operator deploys the newer version again or restores a backup made before it
/// (docs/DEPLOYMENT.md, «Оновлення й повернення до попередньої версії»).
/// </summary>
internal static class KnownMigrations
{
    /// <summary>
    /// The applied migrations this version does not have, in the order they were applied.
    /// </summary>
    /// <param name="applied">The migrations the database records.</param>
    /// <param name="known">The migrations of this version.</param>
    /// <returns>The unknown ones (empty when every one is known).</returns>
    public static IReadOnlyList<string> Unknown(IEnumerable<string> applied, IEnumerable<string> known)
    {
        var ours = known.ToHashSet(StringComparer.Ordinal);
        return [.. applied.Where(migration => !ours.Contains(migration))];
    }

    /// <summary>
    /// Throws when the database records a migration this version does not have.
    /// </summary>
    /// <param name="database">The database of a context.</param>
    /// <param name="name">The database's name, for the message.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The database was migrated by a newer version.</exception>
    public static async Task EnsureAsync(DatabaseFacade database, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var unknown = Unknown(await database.GetAppliedMigrationsAsync(cancellationToken), database.GetMigrations());
        if (unknown.Count > 0)
        {
            throw new InvalidOperationException(
                $"The database {name} was migrated by a newer version of the cabinet (or by one from before its migrations were squashed: docs/migration-squashes.md): this version does not know its migrations {string.Join(", ", unknown)}. "
                + "Deploy that version again, or restore the database from a backup made before it (docs/DEPLOYMENT.md, «Оновлення й повернення до попередньої версії»).");
        }
    }
}
