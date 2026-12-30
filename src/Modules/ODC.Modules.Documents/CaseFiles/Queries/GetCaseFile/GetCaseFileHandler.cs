using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Queries.GetCaseFile;

/// <summary>
/// Reads the case.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="holds">The legal holds.</param>
internal sealed class GetCaseFileHandler(OrganizationDbContext db, CaseFileDesk desk, LegalHolds holds) : IRequestHandler<GetCaseFileQuery, Result<CaseFileDetailsDto>>
{
    /// <inheritdoc />
    public async Task<Result<CaseFileDetailsDto>> HandleAsync(GetCaseFileQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await db.CaseFiles.AsNoTracking()
            .Include(static c => c.OrganizationUnit)
            .Include(static c => c.ClosedBy)
            .Include(static c => c.TransferredBy)
            .FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);
        if (found is null || !(await desk.GetViewScopeAsync(cancellationToken)).Contains(found.OrganizationUnitId))
        {
            return CaseFileDesk.NotFound();
        }

        var canKeep = (await desk.GetKeepScopeAsync(cancellationToken)).Contains(found.OrganizationUnitId);
        var canHold = (await desk.GetDestroyScopeAsync(cancellationToken)).Contains(found.OrganizationUnitId);
        var works = canKeep || canHold;
        var act = works && found.DestructionActId is { } actId
            ? await db.DestructionActs.AsNoTracking().FirstOrDefaultAsync(a => a.Id == actId, cancellationToken)
            : null;
        return new CaseFileDetailsDto(
            found.Id,
            found.Year,
            found.Index,
            found.Title,
            found.OrganizationUnitId,
            found.OrganizationUnit!.Name,
            found.RetentionKind,
            found.RetentionYears,
            found.ScheduleReference,
            found.Notes,
            found.State,
            found.DocumentCount,
            found.ClosedAt,
            found.ClosedBy?.FullName,
            found.RetainUntil,
            found.HasExpired(desk.Today),
            found.TransferredAt,
            found.TransferredBy?.FullName,
            act?.Id,
            act?.Name,
            found.DestroyedAt,
            await holds.HeldCases().ContainsAsync(found.Id, cancellationToken),
            works ? await holds.ListAsync(found.Id, [], cancellationToken) : [],
            canKeep,
            canHold,
            CaseFileDesk.RevisionOf(found));
    }
}
