using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Files;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Names the files the jobs of an organization still have: given ones and prepared ones.
/// </summary>
internal sealed class JobFileReferences : IStoredFileReferences
{
    /// <summary>
    /// The category of the files. They are in no backup: a restored organization has no jobs.
    /// </summary>
    public const string StorageCategory = "jobs";

    /// <inheritdoc />
    public IReadOnlyCollection<string> Categories { get; } = [StorageCategory];

    /// <summary>
    /// Whether a key is of this category: a row says which file is deleted, and it never says so of another's.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsOwn(string? key) => key?.StartsWith(StorageCategory + "/", StringComparison.Ordinal) == true;

    /// <inheritdoc />
    /// <remarks>
    /// A prepared list names people, and neither a quota nor an erasure sees one without a row (review R5-F03). None is the
    /// only copy of anything: it is made or given again.
    /// </remarks>
    public TimeSpan? GraceOf(string category) => TimeSpan.FromDays(1);

    /// <inheritdoc />
    public async Task<IReadOnlySet<string>> FindAsync(DbContext db, IReadOnlyList<string> keys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var jobs = db.Set<BackgroundJob>();
        var named = new HashSet<string>(StringComparer.Ordinal);
        named.UnionWith(await jobs.Where(j => j.SourceStorageKey != null && keys.Contains(j.SourceStorageKey)).Select(static j => j.SourceStorageKey!).ToListAsync(cancellationToken));
        named.UnionWith(await jobs.Where(j => j.ResultStorageKey != null && keys.Contains(j.ResultStorageKey)).Select(static j => j.ResultStorageKey!).ToListAsync(cancellationToken));
        return named;
    }
}
