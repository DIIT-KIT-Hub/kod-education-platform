using ODC.Modules.Documents.Documents.Import.Services;
using ODC.Modules.Documents.Documents.Views.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Import.Queries.DownloadImportContainer;

/// <summary>
/// Handles <see cref="DownloadImportContainerQuery"/>.
/// </summary>
/// <param name="imports">Finds the import.</param>
/// <param name="storage">The private storage.</param>
/// <param name="activity">Records the download.</param>
internal sealed class DownloadImportContainerHandler(DocumentImports imports, IFileStorage storage, DocumentActivity activity) : IRequestHandler<DownloadImportContainerQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(DownloadImportContainerQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await imports.FindAsync(request.Id, isTracked: false, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var file = found.Value.Container;
        var stream = await storage.OpenReadAsync(file.StorageKey, cancellationToken);
        await activity.RecordDownloadAsync(found.Value.DocumentId, DocumentFileKind.ImportedContainer);
        return new DownloadableFile(stream, file.FileName, file.ContentType);
    }
}
