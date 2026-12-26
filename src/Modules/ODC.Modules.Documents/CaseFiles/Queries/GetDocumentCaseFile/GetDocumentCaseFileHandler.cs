using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Dtos;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Queries.GetDocumentCaseFile;

/// <summary>
/// Reads the case of the document. A guest is told nothing about it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="holds">The legal holds.</param>
/// <param name="documents">Which documents the user sees.</param>
/// <param name="visibility">Whether the user is a guest.</param>
internal sealed class GetDocumentCaseFileHandler(OrganizationDbContext db, CaseFileDesk desk, LegalHolds holds, DocumentService documents, DocumentVisibility visibility)
    : IRequestHandler<GetDocumentCaseFileQuery, Result<DocumentCaseFileDto>>
{
    /// <inheritdoc />
    public async Task<Result<DocumentCaseFileDto>> HandleAsync(GetDocumentCaseFileQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.DocumentId;
        if (!await documents.IsVisibleAsync(id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        if (visibility.IsGuest)
        {
            return new DocumentCaseFileDto(null, null, IsHeld: false, [], CanFile: false, CanHold: false);
        }

        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (document is null)
        {
            return DocumentService.NotFound();
        }

        var caseFile = document.CaseFileId is { } filedInto
            ? await db.CaseFiles.AsNoTracking().FirstOrDefaultAsync(c => c.Id == filedInto, cancellationToken)
            : null;
        var seesCase = caseFile is not null && (await desk.GetViewScopeAsync(cancellationToken)).Contains(caseFile.OrganizationUnitId);
        var keeps = (await desk.GetKeepScopeAsync(cancellationToken)).Contains(document.OrganizationUnitId);
        var decides = (await desk.GetDestroyScopeAsync(cancellationToken)).Contains(document.OrganizationUnitId);
        var listed = keeps || decides ? await holds.ListAsync(caseFile?.Id, [id], cancellationToken) : [];
        return new DocumentCaseFileDto(
            seesCase && caseFile is not null ? new CaseFileRefDto(caseFile.Id, caseFile.Year, caseFile.Index, caseFile.Title, caseFile.State) : null,
            seesCase ? document.FiledAt : null,
            listed.Count > 0,
            listed,
            keeps && document.CanBeFiled && !document.IsAnnex && caseFile is null or { State: CaseFileState.Open },
            decides && document.CanBeFiled);
    }
}
