using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// Finds an invitation its author wants to send again or to end.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">Decides who sees the document.</param>
internal sealed class AuthoredInvitations(OrganizationDbContext db, ICurrentUser currentUser, DocumentService desk)
{
    /// <summary>
    /// Finds the invitation of the present sending of one's own document.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The invitation with its document, tracked, or the refusal.</returns>
    public async Task<Result<(ExternalInvitation Invitation, Document Document)>> FindAsync(Guid documentId, Guid invitationId, CancellationToken cancellationToken)
    {
        var found = await desk.FindPackageAsync(db.Documents.Include(static d => d.Signers), documentId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var document = found.Value.Main;
        if (document.AuthorId != currentUser.Id)
        {
            return Error.Forbidden(Texts.T("Запрошеннями керує лише автор документа."));
        }

        if (await db.Set<ExternalInvitation>().FirstOrDefaultAsync(i => i.Id == invitationId && i.DocumentId == documentId, cancellationToken) is not { } invitation)
        {
            return Error.NotFound();
        }

        return invitation.SentAt == document.SubmittedAt && ExternalInvitations.IsAwaited(document, invitation.InvitedSignerId)
            ? (invitation, document)
            : Error.Conflict(Texts.T("Документ більше не очікує рішення цієї особи. Оновіть сторінку."));
    }
}
