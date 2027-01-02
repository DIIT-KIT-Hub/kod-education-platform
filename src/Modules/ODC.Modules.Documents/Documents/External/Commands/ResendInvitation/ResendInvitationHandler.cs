using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.External.Domain;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Commands.ResendInvitation;

/// <summary>
/// Handles <see cref="ResendInvitationCommand"/>.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="authored">Finds the author's own invitation.</param>
/// <param name="invitations">Makes the code and its letter.</param>
/// <param name="audit">The audit trail.</param>
internal sealed class ResendInvitationHandler(OrganizationDbContext db, AuthoredInvitations authored, ExternalInvitations invitations, IAuditLogger audit)
    : IRequestHandler<ResendInvitationCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ResendInvitationCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await authored.FindAsync(request.DocumentId, request.InvitationId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var (invitation, document) = found.Value;
        if (!invitations.MaySend(invitation))
        {
            return new Error(
                ExternalInvitations.LimitCode,
                Texts.T("Сьогодні цій особі вже надіслано {0} листи. Наступний можна надіслати завтра.", ExternalInvitation.MaxLettersPerDay),
                ErrorType.TooManyRequests) { RetryAfter = TimeSpan.FromHours(1) };
        }

        if (invitations.CheckEuropean(document.FindInvited(invitation.InvitedSignerId)?.IsEuropean == true, document.SignatureInternational) is { } closed)
        {
            return closed;
        }

        if (await invitations.CheckSendingAsync(1, cancellationToken) is { } refused)
        {
            return refused;
        }

        invitations.Renew(invitation);
        invitations.Record(AuditActions.ExternalInvitationResent, document, invitation.InvitedSignerId);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.DiscardChanges();
            audit.Discard();
            return Error.Concurrency();
        }

        // Lost with the process, the letter is sent by the background work: the code waits in the database, encrypted.
        await invitations.SendLettersAsync(document, cancellationToken);
        return Result.Success();
    }
}
