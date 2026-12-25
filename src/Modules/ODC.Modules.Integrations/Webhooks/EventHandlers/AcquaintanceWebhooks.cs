using Microsoft.EntityFrameworkCore;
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
/// Queues <see cref="WebhookEvents.AcquaintanceCompleted"/> when the last person of a round acknowledged the document. A
/// second delivery of the event queues nothing twice.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="facts">Reads the round.</param>
/// <param name="message">The outbox message being delivered.</param>
/// <param name="organization">The organization.</param>
/// <param name="schedule">Tells the delivery that there is something to send.</param>
/// <param name="time">The clock.</param>
internal sealed class AcquaintanceWebhooks(
    OrganizationDbContext db,
    IAcquaintanceFacts facts,
    DeliveredMessage message,
    OrganizationContext organization,
    WebhookSchedule schedule,
    TimeProvider time) : IDomainEventHandler<AcquaintanceCompleted>
{
    /// <inheritdoc />
    public async Task HandleAsync(AcquaintanceCompleted domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var subscriptions = await db.WebhookSubscriptions.AsNoTracking().Where(static s => s.IsActive).ToListAsync(cancellationToken);
        subscriptions.RemoveAll(static s => !s.ListEvents().Contains(WebhookEvents.AcquaintanceCompleted, StringComparer.Ordinal));
        if (subscriptions.Count == 0 || await facts.GetRoundAsync(domainEvent.RoundId, cancellationToken) is not { CompletedAt: { } completedAt } round)
        {
            return;
        }

        var here = organization.Require();
        var now = time.GetUtcNow();
        var eventId = message.Id ?? Guid.CreateVersion7();
        var queued = await db.WebhookDeliveries.Where(d => d.EventId == eventId).Select(static d => d.SubscriptionId).ToListAsync(cancellationToken);
        subscriptions.RemoveAll(s => queued.Contains(s.Id));
        if (subscriptions.Count == 0)
        {
            return;
        }

        foreach (var subscription in subscriptions)
        {
            var id = Guid.CreateVersion7();
            var body = WebhookPayload.OfAcquaintance(id, WebhookEvents.AcquaintanceCompleted, completedAt, here, round);
            db.WebhookDeliveries.Add(new WebhookDelivery(id, subscription.Id, eventId, WebhookEvents.AcquaintanceCompleted, body, now));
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
