using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Modules.Integrations.Webhooks.Persistence;
using ODC.Modules.Integrations.Webhooks.Services;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;

namespace ODC.Modules.Integrations.Webhooks.EventHandlers;

/// <summary>
/// Puts the events of a document's signing, its registration and its annulment into the queue of every active webhook that asked for them. Nothing is sent here:
/// the sender does it later (<see cref="WebhookSender"/>). A second delivery of the same message adds nothing (the unique
/// index of the webhook, the message and the event).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="facts">Reads where the signing stands (the module Documents).</param>
/// <param name="message">The message being delivered.</param>
/// <param name="organization">The organization.</param>
/// <param name="schedule">Wakes the sender.</param>
/// <param name="time">The clock.</param>
internal sealed class DocumentWebhooks(
    OrganizationDbContext db,
    IDocumentFacts facts,
    DeliveredMessage message,
    OrganizationContext organization,
    WebhookSchedule schedule,
    TimeProvider time) : IDomainEventHandler<DocumentSigningProgressed>, IDomainEventHandler<DocumentRegistered>, IDomainEventHandler<DocumentAnnulled>
{
    /// <inheritdoc />
    public Task HandleAsync(DocumentSigningProgressed domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        // Review R10-E10: a person without an account is told as nobody, never by an identifier no account has.
        return QueueAsync(domainEvent.DocumentId, domainEvent.UserId, (document, occurredAt) => DocumentEvents.Of(document, domainEvent.ActorId, occurredAt, domainEvent.Step), cancellationToken);
    }

    /// <inheritdoc />
    public Task HandleAsync(DocumentRegistered domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return QueueAsync(domainEvent.DocumentId, domainEvent.RegistrarId, static (_, _) => [WebhookEvents.Registered], cancellationToken);
    }

    /// <inheritdoc />
    public Task HandleAsync(DocumentAnnulled domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return QueueAsync(domainEvent.DocumentId, domainEvent.ActorId, static (_, _) => [WebhookEvents.Annulled], cancellationToken);
    }

    /// <summary>
    /// Queues the events for the webhooks that asked for them.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="actorId">Who acted, or <see langword="null"/> for the cabinet itself or a person without an account.</param>
    /// <param name="eventsOf">The public events by where the document stands and when it happened.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task QueueAsync(Guid documentId, Guid? actorId, Func<DocumentSigningFactsDto, DateTimeOffset, IReadOnlyList<string>> eventsOf, CancellationToken cancellationToken)
    {
        var subscriptions = await db.WebhookSubscriptions.AsNoTracking().Where(static s => s.IsActive).ToListAsync(cancellationToken);
        if (subscriptions.Count == 0 || await facts.GetSigningAsync(documentId, cancellationToken) is not { } document)
        {
            return;
        }

        var here = organization.Require();
        var now = time.GetUtcNow();
        var eventId = message.Id ?? Guid.CreateVersion7();
        var occurredAt = await db.Set<OutboxMessage>().Where(m => m.Id == eventId).Select(static m => (DateTimeOffset?)m.OccurredAt).FirstOrDefaultAsync(cancellationToken) ?? now;
        var events = eventsOf(document, occurredAt);
        var queued = await db.WebhookDeliveries.Where(d => d.EventId == eventId).Select(static d => new { d.SubscriptionId, d.EventType }).ToListAsync(cancellationToken);
        var added = false;
        foreach (var subscription in subscriptions)
        {
            foreach (var type in events.Intersect(subscription.ListEvents(), StringComparer.Ordinal))
            {
                if (queued.Exists(d => d.SubscriptionId == subscription.Id && d.EventType == type))
                {
                    continue;
                }

                var id = Guid.CreateVersion7();
                db.WebhookDeliveries.Add(new WebhookDelivery(id, subscription.Id, eventId, type, WebhookPayload.OfDocument(id, type, occurredAt, here, document, actorId), now));
                added = true;
            }
        }

        if (!added)
        {
            return;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, WebhookConfiguration.EventIndex))
        {
            // Another delivery of the same message was a moment faster: its rows are these.
            db.DiscardChanges();
        }

        schedule.Announce(here.Id, now);
    }
}
