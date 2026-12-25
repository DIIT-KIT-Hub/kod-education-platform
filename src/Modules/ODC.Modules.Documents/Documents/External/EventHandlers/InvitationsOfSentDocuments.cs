using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Documents.External.EventHandlers;

/// <summary>
/// Invites the people without an account when a document is sent, and ends the invitations a withdrawal, a refusal or a change
/// left behind.
/// </summary>
/// <param name="invitations">The invitations.</param>
internal sealed class InvitationsOfSentDocuments(ExternalInvitations invitations) : IDomainEventHandler<DocumentSigningProgressed>
{
    /// <inheritdoc />
    public Task HandleAsync(DocumentSigningProgressed domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return invitations.SettleAsync(domainEvent.DocumentId, cancellationToken);
    }
}
