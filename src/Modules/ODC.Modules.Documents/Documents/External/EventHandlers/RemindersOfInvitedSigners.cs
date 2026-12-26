using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Documents.External.EventHandlers;

/// <summary>
/// Sends the letter that reminds an invited person of the deadline.
/// </summary>
/// <param name="invitations">The invitations.</param>
internal sealed class RemindersOfInvitedSigners(ExternalInvitations invitations) : IDomainEventHandler<ExternalSignerDeadlineDue>
{
    /// <inheritdoc />
    public Task HandleAsync(ExternalSignerDeadlineDue domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return invitations.RemindAsync(domainEvent, cancellationToken);
    }
}
