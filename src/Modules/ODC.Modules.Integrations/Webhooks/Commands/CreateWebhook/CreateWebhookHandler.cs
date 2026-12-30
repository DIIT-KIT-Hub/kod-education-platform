using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Modules.Integrations.Webhooks.Dtos;
using ODC.Modules.Integrations.Webhooks.Options;
using ODC.Modules.Integrations.Webhooks.Persistence;
using ODC.Modules.Integrations.Webhooks.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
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
/// <param name="audit">The audit trail.</param>
internal sealed class CreateWebhookHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    WebhookService webhooks,
    WebhookSecrets secrets,
    IOptions<WebhookOptions> options,
    IAuditLogger audit) : IRequestHandler<CreateWebhookCommand, Result<WebhookSecretDto>>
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

        var created = await DomainErrors.RunGuardedAsync<WebhookSecretDto>(() => ModelRules.InTransactionAsync<Result<WebhookSecretDto>>(
            db,
            async ct =>
            {
                // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
                db.DiscardChanges();
                audit.Discard();
                await CountLimits.LockAsync(db, "webhooks", null, ct);
                var limit = options.Value.MaxPerOrganization;
                if (await db.WebhookSubscriptions.CountAsync(ct) >= limit)
                {
                    return Error.Conflict(Texts.T("В організації вже {0} вебхуків — це найбільша кількість. Видаліть зайвий і створіть новий.", limit), LimitCode);
                }

                var subscription = new WebhookSubscription(me);
                subscription.Set(request.Name, WebhookAddress.Normalize(request.Url, options.Value.ListPorts()), request.Events, request.IsActive);
                var secret = WebhookSecrets.Create();
                subscription.SetSecret(secrets.Protect(subscription.Id, secret));
                db.WebhookSubscriptions.Add(subscription);
                var saved = await webhooks.SaveAsync(subscription, AuditActions.WebhookCreated, ct);
                return saved.IsSuccess ? new WebhookSecretDto(subscription.Id, secret) : saved.Error;
            },
            async (saved, ct) => saved.IsSuccess && await db.WebhookSubscriptions.AnyAsync(s => s.Id == saved.Value.Id, ct),
            cancellationToken));
        if (created.IsSuccess)
        {
            webhooks.Wake();
        }

        return created;
    }
}
