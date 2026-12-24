using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Webhooks.Commands.DeleteWebhook;

/// <summary>
/// Deletes a webhook with its deliveries.
/// </summary>
/// <param name="Id">The webhook.</param>
[RequirePermission(Permissions.Integrations.Manage)]
public sealed record DeleteWebhookCommand(Guid Id) : ICommand<Result>;
