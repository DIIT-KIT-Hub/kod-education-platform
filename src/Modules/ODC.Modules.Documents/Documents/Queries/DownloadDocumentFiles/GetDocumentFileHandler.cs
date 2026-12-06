using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Queries.DownloadDocumentFiles;

/// <summary>
/// Opens the document file.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="desk">The shared document rules.</param>
/// <param name="fileStorage">The private file storage.</param>
internal sealed class GetDocumentFileHandler(OrganizationDbContext db, DocumentService desk, IFileStorage fileStorage) : IRequestHandler<GetDocumentFileQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(GetDocumentFileQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await desk.IsVisibleAsync(request.Id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        var file = await db.Documents.AsNoTracking().Where(d => d.Id == request.Id).Select(static d => d.File).FirstAsync(cancellationToken);
        var stream = await fileStorage.OpenReadAsync(file.StorageKey, cancellationToken);
        return new DownloadableFile(stream, file.FileName, file.ContentType);
    }
}
