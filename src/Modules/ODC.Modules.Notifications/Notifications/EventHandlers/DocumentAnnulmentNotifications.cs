using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Tells the author and everybody on the route of a document that its parties annulled it. The reason is not quoted: the card
/// tells it to whoever sees the document.
/// </summary>
/// <param name="facts">Reads the document and its people (the Documents module).</param>
/// <param name="notifier">Creates the notifications.</param>
internal sealed class DocumentAnnulmentNotifications(IDocumentFacts facts, INotifier notifier) : IDomainEventHandler<DocumentAnnulled>
{
    /// <inheritdoc />
    public async Task HandleAsync(DocumentAnnulled domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.GetSigningAsync(domainEvent.DocumentId, cancellationToken) is not { } document)
        {
            return;
        }

        // Nobody is told of a document they no longer see (a former member, review R2-T02): the facts leave them out.
        var people = (document.Participants ?? []).ToHashSet();
        if (document.AuthorSeesIt)
        {
            people.Add(document.AuthorId);
        }

        var draft = new NotificationDraft(
            NotificationKind.DocumentAnnulled,
            domainEvent.ActorId,
            document.Id,
            DocumentSubject.Of(document.RegistrationNumber, document.Title),
            null,
            $"/documents/{document.Id}");
        await notifier.NotifyAsync(draft, people, cancellationToken);
    }
}
