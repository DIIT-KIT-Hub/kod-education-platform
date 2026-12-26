using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Which files the search reads: the file of a document and the one last sent.
/// </summary>
internal static class SearchedFiles
{
    /// <summary>
    /// Whether a document still names a stored file. One the storage does not have any more is expected to be gone when its
    /// document was deleted or given another file since the work began; while the document names it, it is a lost file.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="storageKey">The key of the file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it does.</returns>
    public static async Task<bool> IsNamedAsync(OrganizationDbContext db, Guid documentId, string storageKey, CancellationToken cancellationToken)
        => await db.Documents.AnyAsync(d => d.Id == documentId && d.File.StorageKey == storageKey, cancellationToken)
            || await db.SentVersions.AnyAsync(v => v.DocumentId == documentId && v.File.StorageKey == storageKey, cancellationToken);
}
