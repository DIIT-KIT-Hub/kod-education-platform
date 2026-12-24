using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Modules.Integrations.Webhooks.Persistence;
using ODC.Modules.Integrations.Webhooks.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Webhooks.Commands.DeleteWebhook;

/// <summary>
/// Deletes the webhook; its deliveries go with it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="webhooks">What the slices of the webhooks share.</param>
/// <param name="audit">The audit trail.</param>
internal sealed class DeleteWebhookHandler(OrganizationDbContext db, WebhookService webhooks, IAuditLogger audit) : IRequestHandler<DeleteWebhookCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteWebhookCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await webhooks.FindAsync(request.Id, cancellationToken) is not { } subscription)
        {
            return Error.NotFound();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            db.WebhookSubscriptions.Remove(subscription);
            audit.Add(AuditActions.WebhookDeleted, nameof(WebhookSubscription), subscription.Id.ToString(), WebhookService.Describe(subscription), AuditTrail.Organization);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }
}
