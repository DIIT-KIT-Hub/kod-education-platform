using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Modules.Integrations.Webhooks.Persistence;
using ODC.Modules.Integrations.Webhooks.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Webhooks.Commands.TestWebhook;

/// <summary>
/// Queues the test like any event, so it shows the whole way of a delivery.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="webhooks">What the slices of the webhooks share.</param>
/// <param name="organization">The organization of the request.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="time">The clock.</param>
internal sealed class TestWebhookHandler(OrganizationDbContext db, WebhookService webhooks, OrganizationContext organization, IAuditLogger audit, TimeProvider time) : IRequestHandler<TestWebhookCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(TestWebhookCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await webhooks.FindAsync(request.Id, cancellationToken) is not { } subscription)
        {
            return Error.NotFound();
        }

        if (!subscription.IsActive)
        {
            return WebhookService.Inactive();
        }

        var id = Guid.CreateVersion7();
        var now = time.GetUtcNow();
        db.WebhookDeliveries.Add(new WebhookDelivery(id, subscription.Id, id, WebhookEvents.Ping, WebhookPayload.OfTest(id, WebhookEvents.Ping, now, organization.Require()), now));
        audit.Add(AuditActions.WebhookTested, nameof(WebhookSubscription), subscription.Id.ToString(), WebhookService.Describe(subscription), AuditTrail.Organization);
        await db.SaveChangesAsync(cancellationToken);
        webhooks.Wake();
        return Result.Success();
    }
}
