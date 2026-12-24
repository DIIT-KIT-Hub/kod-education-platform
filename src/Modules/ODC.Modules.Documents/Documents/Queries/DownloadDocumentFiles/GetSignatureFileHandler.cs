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
/// Opens a signature file.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="desk">The shared document rules.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="activity">Records the download.</param>
internal sealed class GetSignatureFileHandler(OrganizationDbContext db, DocumentService desk, IFileStorage fileStorage, DocumentActivity activity) : IRequestHandler<GetSignatureFileQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(GetSignatureFileQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (id, signatureId) = (request.Id, request.SignatureId);
        if (!await desk.IsVisibleAsync(id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        var signature = await db.DocumentSignatures
            .AsNoTracking()
            .Where(s => s.Id == signatureId && s.DocumentId == id)
            .Select(static s => new { s.File, s.Format })
            .FirstOrDefaultAsync(cancellationToken);
        if (signature is null)
        {
            return Error.NotFound(Texts.T("Підпис не знайдено."));
        }

        var documentName = await db.Documents.AsNoTracking().Where(d => d.Id == id).Select(static d => d.File.FileName).FirstAsync(cancellationToken);
        var stream = await fileStorage.OpenReadAsync(signature.File.StorageKey, cancellationToken);
        await activity.RecordDownloadAsync(id, DocumentFileKind.Signature);
        return new DownloadableFile(stream, SignedFileName.For(documentName, signature.Format), signature.File.ContentType);
    }
}
