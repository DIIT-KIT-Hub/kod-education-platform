using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Queries.DownloadCaseArchive;

/// <summary>
/// Checks that the user may have every document of the case, records the download and gives the package to be written.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="archive">Writes the package.</param>
internal sealed class DownloadCaseArchiveHandler(OrganizationDbContext db, CaseFileDesk desk, DocumentVisibility visibility, CaseArchive archive)
    : IRequestHandler<DownloadCaseArchiveQuery, Result<CaseArchiveDownload>>
{
    /// <summary>
    /// The error code of a case with documents the user does not see.
    /// </summary>
    public const string HiddenCode = "casefile_documents_hidden";

    /// <inheritdoc />
    public async Task<Result<CaseArchiveDownload>> HandleAsync(DownloadCaseArchiveQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindKeptAsync(request.Id, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var caseFile = found.Value;
        if (caseFile.State is not (CaseFileState.Closed or CaseFileState.Transferred))
        {
            return Error.Validation(Texts.T("Архівний пакет можна завантажити лише для закритої або переданої справи."));
        }

        var documents = db.Documents.AsNoTracking().Where(d => d.CaseFileId == caseFile.Id);
        var visible = await visibility.FilterVisibleAsync(documents, cancellationToken);
        if (await visible.CountAsync(cancellationToken) != await documents.CountAsync(cancellationToken))
        {
            return new Error(HiddenCode, Texts.T("У справі є документи, до яких Ви не маєте доступу. Архівний пакет може завантажити лише той, хто бачить їх усі."), ErrorType.Forbidden);
        }

        desk.Record(AuditActions.CaseFileArchiveDownloaded, caseFile);
        await db.SaveChangesAsync(cancellationToken);
        var id = caseFile.Id;
        return new CaseArchiveDownload(CaseArchive.NameOf(caseFile), (output, ct) => archive.WriteAsync(id, output, ct));
    }
}
