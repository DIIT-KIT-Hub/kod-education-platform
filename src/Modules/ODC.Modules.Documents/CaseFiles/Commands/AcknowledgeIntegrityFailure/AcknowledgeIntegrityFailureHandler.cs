using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.AcknowledgeIntegrityFailure;

/// <summary>
/// Acknowledges the failure. Another server counts it no more after its next round.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Where the user keeps cases.</param>
/// <param name="integrity">Counts the failures left.</param>
/// <param name="alerts">What the readiness tells.</param>
/// <param name="organization">The organization.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="time">The clock.</param>
internal sealed class AcknowledgeIntegrityFailureHandler(
    OrganizationDbContext db,
    CaseFileDesk desk,
    DocumentIntegrity integrity,
    IntegrityAlerts alerts,
    OrganizationContext organization,
    ICurrentUser currentUser,
    IAuditLogger audit,
    TimeProvider time) : IRequestHandler<AcknowledgeIntegrityFailureCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(AcknowledgeIntegrityFailureCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var id = request.DocumentId;
        var document = await db.Documents.AsNoTracking()
            .Where(d => d.Id == id)
            .Select(static d => new { d.OrganizationUnitId, d.RegistrationNumber })
            .FirstOrDefaultAsync(cancellationToken);
        if (document is null
            || !((await desk.GetKeepScopeAsync(cancellationToken)).Contains(document.OrganizationUnitId) || (await desk.GetDestroyScopeAsync(cancellationToken)).Contains(document.OrganizationUnitId)))
        {
            return DocumentService.NotFound();
        }

        var check = await db.DocumentIntegrityChecks.FirstOrDefaultAsync(c => c.DocumentId == id, cancellationToken);
        if (check is null || !check.Acknowledge(me, time.GetUtcNow()))
        {
            return Error.Conflict(Texts.T("Для цього документа немає нової помилки перевірки."));
        }

        audit.Add(AuditActions.DocumentIntegrityAcknowledged, nameof(Document), id.ToString(), document.RegistrationNumber);
        await db.SaveChangesAsync(cancellationToken);
        alerts.Set(organization.Require().Id, await integrity.CountOpenAsync(cancellationToken));
        return Result.Success();
    }
}
