using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Annulment.Services;
using ODC.Modules.Documents.Documents.External.Domain;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Commands.RefuseExternalDocument;

/// <summary>
/// Handles <see cref="RefuseExternalDocumentCommand"/>.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Checks the invitation.</param>
/// <param name="invitations">Writes the audit entry.</param>
/// <param name="annulment">Leaves the document of a refused act of annulment in force.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="time">The clock.</param>
internal sealed class RefuseExternalDocumentHandler(OrganizationDbContext db, ExternalDesk desk, ExternalInvitations invitations, AnnulmentOutcome annulment, IAuditLogger audit, TimeProvider time)
    : IRequestHandler<RefuseExternalDocumentCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(RefuseExternalDocumentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DomainErrors.RunGuardedAsync(async () =>
        {
            for (var attempt = 1; ; attempt++)
            {
                var found = await desk.FindAsync(proven: true, cancellationToken);
                if (!found.IsSuccess)
                {
                    return found.Error;
                }

                var invited = found.Value;
                var now = time.GetUtcNow();
                if (ExternalSigningRules.Refuse(invited.Document, invited.Signer.Id, now) is { } refused)
                {
                    return refused;
                }

                invited.Package.Reject(invited.Signer.Id, request.Reason, now);
                invited.Invitation.End(ExternalInvitationState.Refused, now);
                invitations.Record(AuditActions.ExternalRefused, invited.Document, invited.Signer.Id);
                await annulment.SettleAsync(invited.Package, cancellationToken);
                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                    return Result.Success();
                }
                catch (DbUpdateConcurrencyException) when (attempt < DocumentService.MaxSaveAttempts)
                {
                    db.DiscardChanges();
                    audit.Discard();
                }
            }
        });
    }
}
