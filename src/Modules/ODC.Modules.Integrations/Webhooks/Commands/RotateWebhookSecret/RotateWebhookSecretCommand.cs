using ODC.Modules.Integrations.Webhooks.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Webhooks.Commands.RotateWebhookSecret;

/// <summary>
/// Gives a webhook a new signing secret; the former one signs nothing from then on.
/// </summary>
/// <param name="Id">The webhook.</param>
[RequirePermission(Permissions.Integrations.Manage)]
[RequiresStepUp]
public sealed record RotateWebhookSecretCommand(Guid Id) : ICommand<Result<WebhookSecretDto>>;
