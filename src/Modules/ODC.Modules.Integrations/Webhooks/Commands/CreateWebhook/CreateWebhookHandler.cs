using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Modules.Integrations.Webhooks.Dtos;
using ODC.Modules.Integrations.Webhooks.Options;
using ODC.Modules.Integrations.Webhooks.Persistence;
using ODC.Modules.Integrations.Webhooks.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Webhooks.Commands.CreateWebhook;

/// <summary>
/// Checks the address and the limit, makes the signing secret and answers it once.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="webhooks">What the slices of the webhooks share.</param>
/// <param name="secrets">Protects the secret.</param>
/// <param name="options">The limits.</param>
internal sealed class CreateWebhookHandler(OrganizationDbContext db, ICurrentUser currentUser, WebhookService webhooks, WebhookSecrets secrets, IOptions<WebhookOptions> options) : IRequestHandler<CreateWebhookCommand, Result<WebhookSecretDto>>
{
    /// <summary>The code of the refusal of one webhook too many.</summary>
    public const string LimitCode = "webhook_limit";

    /// <inheritdoc />
    public async Task<Result<WebhookSecretDto>> HandleAsync(CreateWebhookCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var limit = options.Value.MaxPerOrganization;
        if (await db.WebhookSubscriptions.CountAsync(cancellationToken) >= limit)
        {
            return Error.Conflict(Texts.T("В організації вже {0} вебхуків — це найбільша кількість. Видаліть зайвий і створіть новий.", limit), LimitCode);
        }

        return await DomainErrors.RunGuardedAsync<WebhookSecretDto>(async () =>
        {
            var subscription = new WebhookSubscription(me);
            subscription.Set(request.Name, WebhookAddress.Normalize(request.Url, options.Value.ListPorts()), request.Events, request.IsActive);
            var secret = WebhookSecrets.Create();
            subscription.SetSecret(secrets.Protect(subscription.Id, secret));
            db.WebhookSubscriptions.Add(subscription);
            var saved = await webhooks.SaveAsync(subscription, AuditActions.WebhookCreated, cancellationToken);
            return saved.IsSuccess ? new WebhookSecretDto(subscription.Id, secret) : saved.Error;
        });
    }
}
