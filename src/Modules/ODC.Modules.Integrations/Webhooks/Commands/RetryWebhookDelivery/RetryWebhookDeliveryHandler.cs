using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Modules.Integrations.Webhooks.Persistence;
using ODC.Modules.Integrations.Webhooks.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Webhooks.Commands.RetryWebhookDelivery;

/// <summary>
/// Puts the delivery into the queue again with every attempt ahead of it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="webhooks">What the slices of the webhooks share.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="time">The clock.</param>
internal sealed class RetryWebhookDeliveryHandler(OrganizationDbContext db, WebhookService webhooks, IAuditLogger audit, TimeProvider time) : IRequestHandler<RetryWebhookDeliveryCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RetryWebhookDeliveryCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await webhooks.FindAsync(request.Id, cancellationToken) is not { } subscription
            || await db.WebhookDeliveries.FirstOrDefaultAsync(d => d.Id == request.DeliveryId && d.SubscriptionId == request.Id, cancellationToken) is not { } delivery)
        {
            return Error.NotFound();
        }

        if (!subscription.IsActive)
        {
            return WebhookService.Inactive();
        }

        delivery.Requeue(time.GetUtcNow());
        audit.Add(AuditActions.WebhookRedelivered, nameof(WebhookSubscription), subscription.Id.ToString(), $"{WebhookService.Describe(subscription)}: {delivery.EventType}, {delivery.Id}", AuditTrail.Organization);
        await db.SaveChangesAsync(cancellationToken);
        webhooks.Wake();
        return Result.Success();
    }
}
