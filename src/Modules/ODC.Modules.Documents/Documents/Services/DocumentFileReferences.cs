using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Import.Domain;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Modules.Documents.Signing.Services;
using ODC.Modules.Documents.Templates.Domain;
using ODC.Modules.Documents.Templates.Services;
using ODC.Platform.Infrastructure.Files;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// Which stored files the rows of this module name: the files of documents and imports, signatures with their long-term copies, templates, those of the
/// signing tool and those offered in deal rooms. What none of them names is deleted a month after it was written (<c>StoredFileOrphanService</c>).
/// </summary>
/// <remarks>
/// A file being destroyed is still named, by <see cref="DestroyedFile"/>: only <c>DocumentDestruction</c> deletes it, and
/// it forgets the key once the file is gone. A file an evidence record covers is kept as long as the record is.
/// </remarks>
internal sealed class DocumentFileReferences : IStoredFileReferences
{
    /// <inheritdoc />
    public IReadOnlyCollection<string> Categories { get; } = [DocumentFiles.Category, DocumentFiles.SignatureCategory, DocumentTemplateService.Category, SignedFileCleanup.Category, DealRoomOffers.Category];

    /// <inheritdoc />
    public async Task PrepareAsync(string category, DbContext db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        if (string.Equals(category, SignedFileCleanup.Category, StringComparison.Ordinal))
        {
            // A save of the signing tool removes its reservation in the transaction that writes its row, so one whose
            // reservation is gone can no longer be committed: from here none older than its reservation can add a row.
            await db.Set<SignedFileReservation>().Where(r => r.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlySet<string>> FindAsync(DbContext db, IReadOnlyList<string> keys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        IQueryable<string>[] columns =
        [
            db.Set<Document>().IgnoreAutoIncludes().Select(static d => d.File.StorageKey),
            db.Set<SentVersion>().Select(static v => v.File.StorageKey),
            db.Set<DocumentSignature>().Select(static s => s.File.StorageKey),
            db.Set<AnnulledSignature>().Select(static s => s.File.StorageKey),
            db.Set<AnnulledSignature>().Select(static s => s.SignedFile.StorageKey),
            db.Set<DocumentImport>().Select(static i => i.Container.StorageKey),
            db.Set<DocumentTemplate>().Select(static t => t.File.StorageKey),
            db.Set<SignedFile>().Select(static f => f.Signature.StorageKey),
            db.Set<SignedFileOriginal>().Select(static o => o.File.StorageKey),
            db.Set<DealRoomOffer>().Where(static o => o.StorageKey != null).Select(static o => o.StorageKey!),
            db.Set<DestroyedFile>().Select(static f => f.StorageKey),
            db.Set<CaseEvidenceFile>().Select(static f => f.StorageKey),
            db.Set<LongTermCopy>().Where(static c => c.StorageKey != null).Select(static c => c.StorageKey!),
            db.Set<LongTermCopy>().Where(static c => c.PreviousStorageKey != null).Select(static c => c.PreviousStorageKey!),
        ];
        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (var column in columns)
        {
            named.UnionWith(await column.Where(key => keys.Contains(key)).Distinct().ToListAsync(cancellationToken));
        }

        return named;
    }
}
