using ODC.Modules.Integrations.Webhooks.Dtos;
using ODC.Modules.Integrations.Webhooks.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Webhooks.Commands.RotateWebhookSecret;

/// <summary>
/// Makes the secret, keeps it encrypted and answers it once.
/// </summary>
/// <param name="webhooks">What the slices of the webhooks share.</param>
/// <param name="secrets">Protects the secret.</param>
internal sealed class RotateWebhookSecretHandler(WebhookService webhooks, WebhookSecrets secrets) : IRequestHandler<RotateWebhookSecretCommand, Result<WebhookSecretDto>>
{
    /// <inheritdoc />
    public async Task<Result<WebhookSecretDto>> HandleAsync(RotateWebhookSecretCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await webhooks.FindAsync(request.Id, cancellationToken) is not { } subscription)
        {
            return Error.NotFound();
        }

        var rotated = await DomainErrors.RunGuardedAsync<WebhookSecretDto>(async () =>
        {
            var secret = WebhookSecrets.Create();
            subscription.SetSecret(secrets.Protect(subscription.Id, secret));
            var saved = await webhooks.SaveAsync(subscription, AuditActions.WebhookSecretRotated, cancellationToken);
            return saved.IsSuccess ? new WebhookSecretDto(subscription.Id, secret) : saved.Error;
        });
        if (rotated.IsSuccess)
        {
            webhooks.Wake();
        }

        return rotated;
    }
}
