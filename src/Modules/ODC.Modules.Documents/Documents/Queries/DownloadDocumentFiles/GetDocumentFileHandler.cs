using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Documents.Views.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Queries.DownloadDocumentFiles;

/// <summary>
/// Opens the document file: the one the person was sent while the author corrects the document (review R2-C02).
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="desk">The shared document rules.</param>
/// <param name="visibility">Which version of the document the user sees.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="activity">Records the download.</param>
internal sealed class GetDocumentFileHandler(OrganizationDbContext db, DocumentService desk, DocumentVisibility visibility, IFileStorage fileStorage, DocumentActivity activity) : IRequestHandler<GetDocumentFileQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(GetDocumentFileQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await desk.IsVisibleAsync(request.Id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().Include(static d => d.SentVersion).FirstAsync(d => d.Id == request.Id, cancellationToken);
        var file = (await visibility.FindShownVersionAsync(document, cancellationToken))?.File ?? document.File;
        var stream = await fileStorage.OpenReadAsync(file.StorageKey, cancellationToken);
        await activity.RecordDownloadAsync(request.Id, DocumentFileKind.Document);
        return new DownloadableFile(stream, file.FileName, file.ContentType);
    }
}
