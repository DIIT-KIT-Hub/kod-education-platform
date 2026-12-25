using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.External.Domain;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Commands.RevokeInvitation;

/// <summary>
/// Handles <see cref="RevokeInvitationCommand"/>.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="authored">Finds the author's own invitation.</param>
/// <param name="invitations">Writes the audit entry.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="time">The clock.</param>
internal sealed class RevokeInvitationHandler(OrganizationDbContext db, AuthoredInvitations authored, ExternalInvitations invitations, IAuditLogger audit, TimeProvider time)
    : IRequestHandler<RevokeInvitationCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RevokeInvitationCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await authored.FindAsync(request.DocumentId, request.InvitationId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var (invitation, document) = found.Value;
        if (!invitation.IsLive)
        {
            return Result.Success();
        }

        // Whoever was signing by it signs no more: the turn is free for the others.
        document.EndSigning(invitation.InvitedSignerId);
        invitation.End(ExternalInvitationState.Revoked, time.GetUtcNow());
        invitations.Record(AuditActions.ExternalInvitationRevoked, document, invitation.InvitedSignerId);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            // Signed at this very moment, perhaps: the author looks at the card again.
            db.DiscardChanges();
            audit.Discard();
            return Error.Concurrency();
        }
    }
}
