using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.PlaceDocumentHold;

/// <summary>
/// Places the hold; the case the document lies in is changed in the same save.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="documents">Which documents the user sees.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="time">The clock.</param>
internal sealed class PlaceDocumentHoldHandler(
    OrganizationDbContext db,
    CaseFileDesk desk,
    DocumentService documents,
    ICurrentUser currentUser,
    IAuditLogger audit,
    TimeProvider time) : IRequestHandler<PlaceDocumentHoldCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(PlaceDocumentHoldCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var id = request.DocumentId;
        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (document is null || !await documents.IsVisibleAsync(id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        if (!(await desk.GetDestroyScopeAsync(cancellationToken)).Contains(document.OrganizationUnitId))
        {
            return Error.Forbidden();
        }

        if (!document.CanBeFiled)
        {
            return Error.Validation(Texts.T("Заборонити знищення можна лише для підписаного або погодженого документа."));
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            var now = time.GetUtcNow();
            db.LegalHolds.Add(new LegalHold(caseFileId: null, id, request.Reason, me, now));
            if (document.CaseFileId is { } filedInto)
            {
                (await db.CaseFiles.SingleAsync(c => c.Id == filedInto, cancellationToken)).NoteHold(now);
            }

            audit.Add(AuditActions.LegalHoldPlaced, nameof(Document), id.ToString(), document.RegistrationNumber);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }
}
