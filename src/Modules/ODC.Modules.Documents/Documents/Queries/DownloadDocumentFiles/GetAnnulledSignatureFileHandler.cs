using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Documents.Views.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Queries.DownloadDocumentFiles;

/// <summary>
/// Opens a file kept with an annulled signature the reader is told of on the card.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="access">Whether the reader sees the document and since when its former versions are theirs.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="activity">Records the download.</param>
internal sealed class GetAnnulledSignatureFileHandler(OrganizationDbContext db, DocumentAccess access, IFileStorage fileStorage, DocumentActivity activity) : IRequestHandler<GetAnnulledSignatureFileQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(GetAnnulledSignatureFileQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await access.FindAsync(request.Id, cancellationToken) is not { } reading)
        {
            return DocumentService.NotFound();
        }

        var annulled = db.AnnulledSignatures.AsNoTracking().Where(s => s.Id == request.SignatureId && s.DocumentId == request.Id);
        if (reading.FormerSince is { } since)
        {
            annulled = annulled.Where(s => s.AnnulledAt >= since);
        }

        var signature = await annulled
            .Select(static s => new { s.File, s.SignedFile, s.Format })
            .FirstOrDefaultAsync(cancellationToken);
        if (signature is null)
        {
            return Error.NotFound(Texts.T("Підпис не знайдено."));
        }

        if (request.SignedVersion)
        {
            var version = await fileStorage.OpenReadAsync(signature.SignedFile.StorageKey, cancellationToken);
            await activity.RecordDownloadAsync(request.Id, DocumentFileKind.AnnulledVersion);
            return new DownloadableFile(version, signature.SignedFile.FileName, signature.SignedFile.ContentType);
        }

        var stream = await fileStorage.OpenReadAsync(signature.File.StorageKey, cancellationToken);
        await activity.RecordDownloadAsync(request.Id, DocumentFileKind.AnnulledSignature);
        return new DownloadableFile(stream, SignedFileName.For(signature.SignedFile.FileName, signature.Format), signature.File.ContentType);
    }
}
