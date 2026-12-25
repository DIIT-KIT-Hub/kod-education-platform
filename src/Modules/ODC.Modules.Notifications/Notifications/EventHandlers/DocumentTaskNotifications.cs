using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Tells those asked beside somebody — the others of a group, a substitute, the person a substitute stood in for — that
/// the task is done, and the author with those who manage the document that a step has nobody to act on it.
/// </summary>
/// <param name="facts">Reads the document (the Documents module).</param>
/// <param name="route">Reads the steps nobody can act on.</param>
/// <param name="notifier">Creates the notifications.</param>
internal sealed class DocumentTaskNotifications(IDocumentFacts facts, IRouteFacts route, INotifier notifier)
    : IDomainEventHandler<DocumentTaskTaken>, IDomainEventHandler<DocumentStepUnfilled>, IDomainEventHandler<DocumentSigningProgressed>
{
    /// <inheritdoc />
    public async Task HandleAsync(DocumentTaskTaken domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.GetSigningAsync(domainEvent.DocumentId, cancellationToken) is not { } document)
        {
            return;
        }

        var draft = new NotificationDraft(NotificationKind.DocumentTaskDone, domainEvent.ActorId, document.Id, DocumentSubject.Of(document.RegistrationNumber, document.Title), null, $"/documents/{document.Id}");
        await notifier.NotifyAsync(draft, domainEvent.UserIds, cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleAsync(DocumentStepUnfilled domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await route.GetUnfilledAsync(domainEvent.DocumentId, cancellationToken) is not { } document)
        {
            return;
        }

        var draft = new NotificationDraft(NotificationKind.DocumentStepUnfilled, null, domainEvent.DocumentId, DocumentSubject.Of(document.RegistrationNumber, document.Title), domainEvent.Step, $"/documents/{domainEvent.DocumentId}");
        await notifier.NotifyAsync(draft, document.People, cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleAsync(DocumentSigningProgressed domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await route.GetUnfilledAsync(domainEvent.DocumentId, cancellationToken) is null)
        {
            // Somebody was found, or the document left its route: there is nothing to do about the step any more.
            await notifier.SettleAsync(domainEvent.DocumentId, NotificationKind.DocumentStepUnfilled, [], cancellationToken);
        }
    }
}
