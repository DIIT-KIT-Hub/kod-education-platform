using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.PlaceCaseFileHold;

/// <summary>
/// Places the hold. The case is changed in the same save, so an execution of an act beginning at the same moment loses or
/// this one does.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="time">The clock.</param>
internal sealed class PlaceCaseFileHoldHandler(OrganizationDbContext db, CaseFileDesk desk, ICurrentUser currentUser, TimeProvider time) : IRequestHandler<PlaceCaseFileHoldCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(PlaceCaseFileHoldCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var scope = await desk.GetDestroyScopeAsync(cancellationToken);
        var caseFile = await db.CaseFiles.FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);
        if (caseFile is null || !scope.Contains(caseFile.OrganizationUnitId))
        {
            return CaseFileDesk.NotFound();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            var now = time.GetUtcNow();
            db.LegalHolds.Add(new LegalHold(caseFile.Id, documentId: null, request.Reason, me, now));
            caseFile.NoteHold(now);
            desk.Record(AuditActions.LegalHoldPlaced, caseFile);
            return await desk.SaveAsync(cancellationToken);
        });
    }
}
