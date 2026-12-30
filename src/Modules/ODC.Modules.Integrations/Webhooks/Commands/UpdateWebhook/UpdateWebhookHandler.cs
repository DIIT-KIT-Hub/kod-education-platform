using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Modules.Integrations.Webhooks.Options;
using ODC.Modules.Integrations.Webhooks.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Webhooks.Commands.UpdateWebhook;

/// <summary>
/// Checks the address and saves the webhook; its secret stays.
/// </summary>
/// <param name="webhooks">What the slices of the webhooks share.</param>
/// <param name="options">The limits.</param>
internal sealed class UpdateWebhookHandler(WebhookService webhooks, IOptions<WebhookOptions> options) : IRequestHandler<UpdateWebhookCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateWebhookCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await webhooks.FindAsync(request.Id, cancellationToken) is not { } subscription)
        {
            return Error.NotFound();
        }

        if (Revisions.IsStale(request.Revision, WebhookService.RevisionOf(subscription)))
        {
            return Error.Concurrency();
        }

        var saved = await DomainErrors.RunGuardedAsync(async () =>
        {
            subscription.Set(request.Name, WebhookAddress.Normalize(request.Url, options.Value.ListPorts()), request.Events, request.IsActive);
            return await webhooks.SaveAsync(subscription, AuditActions.WebhookUpdated, cancellationToken);
        });
        if (saved.IsSuccess)
        {
            webhooks.Wake();
        }

        return saved;
    }
}
