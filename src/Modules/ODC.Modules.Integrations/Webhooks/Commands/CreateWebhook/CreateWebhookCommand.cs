using ODC.Modules.Integrations.Webhooks.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Webhooks.Commands.CreateWebhook;

/// <summary>
/// Sets up a webhook of the organization.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Url">The address.</param>
/// <param name="Events">The names of the events.</param>
/// <param name="IsActive">Whether events are delivered.</param>
[RequirePermission(Permissions.Integrations.Manage)]
[RequiresStepUp]
public sealed record CreateWebhookCommand(string Name, string Url, IReadOnlyList<string> Events, bool IsActive) : ICommand<Result<WebhookSecretDto>>;
