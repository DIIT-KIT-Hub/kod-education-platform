using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Persistence;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Import.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Templates.Domain;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// The stored files of documents: the space an upload takes (audit RATE-01) and what becomes of a stored file whose save
/// did not succeed (audit OBJ-10).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="quota">Holds the space of uploads.</param>
/// <param name="storage">The private file storage.</param>
internal sealed class DocumentFiles(OrganizationDbContext db, StorageQuota quota, IFileStorage storage)
{
    /// <summary>
    /// The folder of the document files in the private storage.
    /// </summary>
    public const string Category = "documents";

    /// <summary>
    /// The folder of the signature files in the private storage.
    /// </summary>
    public const string SignatureCategory = "signatures";

    /// <summary>
    /// Gets how the document files are added up: the current one of every document, the one its signers were sent while it is
    /// being corrected and the versions its annulled signatures keep, each once; and the files offered in deal rooms, to whoever offers them. Signature files are not counted: nobody
    /// chooses how many signatures a document gets, and a signer is never refused for want of space.
    /// </summary>
    private StoredSizes Kept => new(
        StorageArea.Documents,
        async (author, cancellationToken) => await db.Documents
            .Where(d => d.AuthorId == author)
            .Select(static d => new { d.File.StorageKey, d.File.Size })
            .Union(db.AnnulledSignatures
                .Where(s => db.Set<Document>().Any(d => d.Id == s.DocumentId && d.AuthorId == author))
                .Select(static s => new { s.SignedFile.StorageKey, s.SignedFile.Size }))
            .Union(db.SentVersions
                .Where(v => db.Set<Document>().Any(d => d.Id == v.DocumentId && d.AuthorId == author))
                .Select(static v => new { v.File.StorageKey, v.File.Size }))
            .Union(db.Set<DocumentTemplate>().Where(t => t.UploadedById == author).Select(static t => new { t.File.StorageKey, t.File.Size }))
            .Union(db.Set<DocumentImport>().Where(i => i.ImportedById == author).Select(static i => new { i.Container.StorageKey, i.Container.Size }))
            .Union(db.Set<DealRoomOffer>().Where(o => o.SubmittedById == author && o.StorageKey != null).Select(static o => new { StorageKey = o.StorageKey!, o.Size }))
            .SumAsync(static f => (long?)f.Size, cancellationToken) ?? 0,
        async cancellationToken => await db.Documents
            .Select(static d => new { d.File.StorageKey, d.File.Size })
            .Union(db.AnnulledSignatures.Select(static s => new { s.SignedFile.StorageKey, s.SignedFile.Size }))
            .Union(db.SentVersions.Select(static v => new { v.File.StorageKey, v.File.Size }))
            .Union(db.Set<DocumentTemplate>().Select(static t => new { t.File.StorageKey, t.File.Size }))
            .Union(db.Set<DocumentImport>().Select(static i => new { i.Container.StorageKey, i.Container.Size }))
            .Union(db.Set<DealRoomOffer>().Where(static o => o.StorageKey != null).Select(static o => new { StorageKey = o.StorageKey!, o.Size }))
            .SumAsync(static f => (long?)f.Size, cancellationToken) ?? 0);

    /// <summary>
    /// Holds the space of an uploaded document file while it is stored.
    /// </summary>
    /// <param name="author">The author.</param>
    /// <param name="upload">The uploaded file (none: nothing is held).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The space (dispose it after the save), or the refusal of a quota.</returns>
    public Task<Result<StorageLease>> ReserveAsync(Guid author, FileUpload? upload, CancellationToken cancellationToken)
        => quota.ReserveAsync(db, Kept, author, upload?.Length ?? 0, cancellationToken);

    /// <summary>
    /// Deletes the files a saved change left without a use (<see cref="Document.Uses"/>, and no other row names them), after the
    /// database agreed.
    /// </summary>
    /// <param name="document">The saved document, with its signatures, the annulled ones and the sent version loaded.</param>
    /// <param name="storageKeys">The keys of the files it had before the change.</param>
    /// <returns>A task.</returns>
    public async Task DeleteUnusedAsync(Document document, IEnumerable<string> storageKeys)
    {
        ArgumentNullException.ThrowIfNull(document);
        List<string> unused = [.. storageKeys.Where(key => !document.Uses(key))];
        if (unused.Count > 0)
        {
            await DeleteUnnamedAsync(unused);
        }
    }

    /// <summary>
    /// Deletes a stored file whose save did not succeed, unless a row names it after all (a failure after the commit: an
    /// interceptor, a cancelled request). When the check itself fails the file stays: a stray file is unreachable, a
    /// document or a signature without its file is broken.
    /// </summary>
    /// <param name="storageKey">The key of the file.</param>
    /// <returns>A task.</returns>
    public Task DeleteUnsavedAsync(string storageKey)
        => DeleteUnnamedAsync([storageKey]);

    /// <summary>
    /// Deletes the files of a deleted document no row names any more: another document or a template may hold the same stored
    /// file. When the check itself fails they stay, for the sweep of the files nobody names.
    /// </summary>
    /// <param name="storageKeys">The keys of the files.</param>
    /// <returns>A task.</returns>
    public async Task DeleteUnnamedAsync(IReadOnlyCollection<string> storageKeys)
    {
        ArgumentNullException.ThrowIfNull(storageKeys);
        HashSet<string> used;
        try
        {
            used = await FindUsedAsync([.. storageKeys], CancellationToken.None);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            return;
        }

        foreach (var storageKey in storageKeys.Distinct(StringComparer.Ordinal).Where(key => !used.Contains(key)))
        {
            await storage.DeleteAsync(storageKey, CancellationToken.None);
        }
    }

    /// <summary>
    /// Finds the files living documents, signatures, sent versions, imported containers, long-term copies, templates or the offers of deal rooms still use.
    /// </summary>
    /// <param name="keys">The storage keys.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Those in use.</returns>
    public async Task<HashSet<string>> FindUsedAsync(List<string> keys, CancellationToken cancellationToken)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        used.UnionWith(await db.Documents.Where(d => keys.Contains(d.File.StorageKey)).Select(static d => d.File.StorageKey).ToListAsync(cancellationToken));
        used.UnionWith(await db.SentVersions.Where(v => keys.Contains(v.File.StorageKey)).Select(static v => v.File.StorageKey).ToListAsync(cancellationToken));
        used.UnionWith(await db.DocumentSignatures.Where(s => keys.Contains(s.File.StorageKey)).Select(static s => s.File.StorageKey).ToListAsync(cancellationToken));
        used.UnionWith(await db.AnnulledSignatures.Where(s => keys.Contains(s.File.StorageKey)).Select(static s => s.File.StorageKey).ToListAsync(cancellationToken));
        used.UnionWith(await db.AnnulledSignatures.Where(s => keys.Contains(s.SignedFile.StorageKey)).Select(static s => s.SignedFile.StorageKey).ToListAsync(cancellationToken));
        used.UnionWith(await db.Set<DocumentImport>().Where(i => keys.Contains(i.Container.StorageKey)).Select(static i => i.Container.StorageKey).ToListAsync(cancellationToken));
        used.UnionWith(await db.LongTermCopies.Where(c => c.StorageKey != null && keys.Contains(c.StorageKey)).Select(static c => c.StorageKey!).ToListAsync(cancellationToken));
        used.UnionWith(await db.LongTermCopies.Where(c => c.PreviousStorageKey != null && keys.Contains(c.PreviousStorageKey)).Select(static c => c.PreviousStorageKey!).ToListAsync(cancellationToken));
        used.UnionWith(await db.Set<DealRoomOffer>().Where(o => o.StorageKey != null && keys.Contains(o.StorageKey)).Select(static o => o.StorageKey!).ToListAsync(cancellationToken));
        used.UnionWith(await db.Set<DocumentTemplate>().Where(t => keys.Contains(t.File.StorageKey)).Select(static t => t.File.StorageKey).ToListAsync(cancellationToken));
        return used;
    }
}
