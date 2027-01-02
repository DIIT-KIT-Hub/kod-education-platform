using ODC.Modules.Documents.Documents.Import.Domain;
using ODC.Modules.Documents.Documents.Views.Services;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Import.Services;

/// <summary>
/// Opens the reports about an imported document for whoever sees the document.
/// </summary>
/// <param name="imports">Finds the import.</param>
/// <param name="storage">The private storage.</param>
/// <param name="activity">Records the download.</param>
internal sealed class EuropeanReportFiles(DocumentImports imports, IFileStorage storage, DocumentActivity activity)
{
    /// <summary>
    /// Opens a report.
    /// </summary>
    /// <param name="documentId">The document or its annex.</param>
    /// <param name="kind">Which report.</param>
    /// <param name="recorded">What the download is recorded as.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file; not found when the check was not made or the person does not see the document.</returns>
    public async Task<Result<DownloadableFile>> OpenAsync(Guid documentId, EuropeanReportKind kind, DocumentFileKind recorded, CancellationToken cancellationToken)
    {
        var found = await imports.FindAsync(documentId, isTracked: false, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        if (found.Value.EuropeanReports.FirstOrDefault(r => r.Kind == kind) is not { File: var file })
        {
            return Error.NotFound(Texts.T("Звіту про перевірку за списками довіри ЄС немає: цю перевірку не виконано."));
        }

        var stream = await storage.OpenReadAsync(file.StorageKey, cancellationToken);
        await activity.RecordDownloadAsync(found.Value.DocumentId, recorded);
        return new DownloadableFile(stream, file.FileName, file.ContentType);
    }
}
