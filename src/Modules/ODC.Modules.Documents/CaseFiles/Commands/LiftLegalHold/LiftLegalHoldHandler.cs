using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.LiftLegalHold;

/// <summary>
/// Lifts the hold; its row stays.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="time">The clock.</param>
internal sealed class LiftLegalHoldHandler(OrganizationDbContext db, CaseFileDesk desk, ICurrentUser currentUser, IAuditLogger audit, TimeProvider time)
    : IRequestHandler<LiftLegalHoldCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(LiftLegalHoldCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var hold = await db.LegalHolds.FirstOrDefaultAsync(h => h.Id == request.Id, cancellationToken);
        var target = hold is null ? null : await DescribeAsync(hold, cancellationToken);
        if (hold is null || target is null || !(await desk.GetDestroyScopeAsync(cancellationToken)).Contains(target.Value.UnitId))
        {
            return Error.NotFound(Texts.T("Заборону на знищення не знайдено."));
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            hold.Lift(me, time.GetUtcNow());
            audit.Add(AuditActions.LegalHoldLifted, target.Value.EntityType, target.Value.EntityId.ToString(), target.Value.Name);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }

    /// <summary>
    /// Finds what a hold is on.
    /// </summary>
    /// <param name="hold">The hold.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The unit it belongs to and how the audit trail names it.</returns>
    private async Task<(Guid UnitId, string EntityType, Guid EntityId, string Name)?> DescribeAsync(LegalHold hold, CancellationToken cancellationToken)
    {
        if (hold.CaseFileId is { } caseFileId)
        {
            var caseFile = await db.CaseFiles.AsNoTracking().FirstOrDefaultAsync(c => c.Id == caseFileId, cancellationToken);
            return caseFile is null ? null : (caseFile.OrganizationUnitId, nameof(CaseFile), caseFile.Id, caseFile.Name);
        }

        var document = await db.Documents.AsNoTracking()
            .Where(d => d.Id == hold.DocumentId)
            .Select(static d => new { d.Id, d.OrganizationUnitId, Name = d.RegistrationNumber ?? d.Title })
            .FirstOrDefaultAsync(cancellationToken);
        return document is null ? null : (document.OrganizationUnitId, nameof(Document), document.Id, document.Name);
    }
}
