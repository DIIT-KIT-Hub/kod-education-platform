using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Tells the people of a deal room that they were let in, that documents were added, that a file waits for a decision and what
/// was decided about theirs. The notifications are about the room: they name neither a document nor a file. What an event
/// names is checked against the room as it is, since it may be delivered later.
/// </summary>
/// <param name="facts">Reads the room (the Documents module).</param>
/// <param name="notifier">Creates the notifications.</param>
internal sealed class DealRoomNotifications(IDealRoomFacts facts, INotifier notifier)
    : IDomainEventHandler<DealRoomMemberAdded>, IDomainEventHandler<DealRoomDocumentAdded>, IDomainEventHandler<DealRoomOfferMade>, IDomainEventHandler<DealRoomOfferDecided>
{
    /// <inheritdoc />
    public async Task HandleAsync(DealRoomMemberAdded domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var id = domainEvent.RoomId;
        if (await facts.GetAsync(id, cancellationToken) is not { } room)
        {
            return;
        }

        List<Guid> added = [.. domainEvent.People.Intersect(room.Members)];
        await notifier.NotifyAsync(DraftOf(NotificationKind.DealJoined, domainEvent.ActorId, id, room), added, cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleAsync(DealRoomDocumentAdded domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var id = domainEvent.RoomId;

        // A draft the room keeps hidden is no news to those who cannot see it.
        if (await facts.GetAsync(id, cancellationToken) is not { } room || !await facts.ShowsAsync(id, domainEvent.DocumentId, cancellationToken))
        {
            return;
        }

        var draft = DraftOf(NotificationKind.DealDocumentAdded, domainEvent.ActorId, id, room) with { Collect = true };
        await notifier.NotifyAsync(draft, room.Members, cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleAsync(DealRoomOfferMade domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var id = domainEvent.RoomId;
        if (await facts.GetAsync(id, cancellationToken) is not { HasPendingOffers: true } room)
        {
            return;
        }

        var draft = DraftOf(NotificationKind.DealOfferMade, domainEvent.ActorId, id, room) with { Collect = true };
        await notifier.NotifyAsync(draft, room.Leads, cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleAsync(DealRoomOfferDecided domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var id = domainEvent.RoomId;
        if (await facts.GetAsync(id, cancellationToken) is not { } room)
        {
            return;
        }

        // Once nothing waits, the leads are asked for nothing more.
        IReadOnlyList<Guid> nobody = [];
        await notifier.SettleAsync(id, NotificationKind.DealOfferMade, room.HasPendingOffers ? room.Leads : nobody, cancellationToken);
        var kind = domainEvent.IsAccepted ? NotificationKind.DealOfferAccepted : NotificationKind.DealOfferDeclined;
        IReadOnlyList<Guid> submitter = room.Members.Contains(domainEvent.SubmitterId) ? [domainEvent.SubmitterId] : nobody;
        await notifier.NotifyAsync(DraftOf(kind, domainEvent.ActorId, id, room), submitter, cancellationToken);
    }

    /// <summary>
    /// What a notification about the room says.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="actorId">Who caused it.</param>
    /// <param name="id">The room.</param>
    /// <param name="room">Its facts.</param>
    /// <returns>The draft.</returns>
    private static NotificationDraft DraftOf(NotificationKind kind, Guid actorId, Guid id, DealRoomFactsDto room)
        => new(kind, actorId, id, room.Name, null, $"/deals/{id}");
}
