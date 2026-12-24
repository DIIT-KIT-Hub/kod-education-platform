using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Webhooks.Commands.TestWebhook;

/// <summary>
/// Puts a test event (<c>ping</c>) into the queue of a webhook.
/// </summary>
/// <param name="Id">The webhook.</param>
[RequirePermission(Permissions.Integrations.Manage)]
public sealed record TestWebhookCommand(Guid Id) : ICommand<Result>;
