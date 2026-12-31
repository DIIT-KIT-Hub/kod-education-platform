using Microsoft.EntityFrameworkCore;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// Which stored files a module's rows still name (Documents: the files of documents, signatures, templates and the signing
/// tool; Communication: the attachments of chats and of requests to the support). The platform walks the storage and deletes
/// what nobody names (<see cref="StoredFileOrphanService"/>), so every category given to
/// <see cref="Shared.Files.IFileStorage.SaveAsync"/> belongs to exactly one implementation, and every column that holds a
/// storage key is asked by it: one left out loses its files a month after they were stored (<c>StoredFileCategoryTests</c>).
/// </summary>
/// <remarks>
/// A singleton without a state: it works on the database it is given, the master one for the platform's categories
/// (<see cref="Modules.ModuleData.PlatformFileCategories"/>) and the organization's for the others.
/// </remarks>
public interface IStoredFileReferences
{
    /// <summary>
    /// Gets the storage categories whose files the module's rows name.
    /// </summary>
    IReadOnlyCollection<string> Categories { get; }

    /// <summary>
    /// How old a file without a row must be to be deleted.
    /// </summary>
    /// <param name="category">The category.</param>
    /// <returns>The age; <see langword="null"/> for the usual month, which the files people give the cabinet have.</returns>
    TimeSpan? GraceOf(string category) => null;

    /// <summary>
    /// Ends what could still name a file the walk is about to find unnamed, before the first row is asked for (an upload
    /// whose reservation is over). Most modules have nothing of the kind.
    /// </summary>
    /// <param name="category">The category about to be walked.</param>
    /// <param name="db">The database of its rows.</param>
    /// <param name="now">The time.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task PrepareAsync(string category, DbContext db, DateTimeOffset now, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Finds which files are named. Every column that may hold a key is asked, whatever the category: rows of different
    /// kinds may share a file. The reads run in one snapshot, so a key that moves from one row to another is seen.
    /// </summary>
    /// <param name="db">The database of the rows.</param>
    /// <param name="keys">The storage keys, a few hundred at most.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Those that are named.</returns>
    Task<IReadOnlySet<string>> FindAsync(DbContext db, IReadOnlyList<string> keys, CancellationToken cancellationToken);
}
