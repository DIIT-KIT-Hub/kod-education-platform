using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Documents.Views.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Queries.DownloadLongTermCopy;

/// <summary>
/// Opens the long-term copy of a signature file.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="documents">Which documents the user sees.</param>
/// <param name="storage">The private files.</param>
/// <param name="activity">Records the download.</param>
internal sealed class GetLongTermCopyFileHandler(OrganizationDbContext db, DocumentService documents, IFileStorage storage, DocumentActivity activity)
    : IRequestHandler<GetLongTermCopyFileQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(GetLongTermCopyFileQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (id, signatureId) = (request.Id, request.SignatureId);
        if (!await documents.IsVisibleAsync(id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        var copy = await db.LongTermCopies.AsNoTracking()
            .Where(c => c.SignatureId == signatureId && c.DocumentId == id && c.DamagedAt == null)
            .Select(static c => new { c.StorageKey, c.Format })
            .FirstOrDefaultAsync(cancellationToken);
        if (copy?.StorageKey is not { } storageKey)
        {
            return Error.NotFound(Texts.T("Довгострокову копію не знайдено."));
        }

        var contentType = await db.DocumentSignatures.AsNoTracking().Where(s => s.Id == signatureId).Select(static s => s.File.ContentType).FirstAsync(cancellationToken);
        var documentName = await db.Documents.AsNoTracking().Where(d => d.Id == id).Select(static d => d.File.FileName).FirstAsync(cancellationToken);
        var stream = await storage.OpenReadAsync(storageKey, cancellationToken);
        await activity.RecordDownloadAsync(id, DocumentFileKind.LongTermCopy);
        return new DownloadableFile(stream, NameOf(documentName, copy.Format), contentType);
    }

    /// <summary>
    /// Names a copy so that nobody takes it for the original: the name of the signature file with <c>-long-term</c>.
    /// </summary>
    /// <param name="documentName">The name of the document's file.</param>
    /// <param name="format">The format of the signature.</param>
    /// <returns>The name.</returns>
    internal static string NameOf(string documentName, SignatureFormat format)
    {
        var name = SignedFileName.For(documentName, format);
        return $"{Path.GetFileNameWithoutExtension(name)}-long-term{Path.GetExtension(name)}";
    }
}
