using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Webhooks.Commands.RetryWebhookDelivery;

/// <summary>
/// Sends a delivery again, whatever became of it.
/// </summary>
/// <param name="Id">The webhook.</param>
/// <param name="DeliveryId">The delivery.</param>
[RequirePermission(Permissions.Integrations.Manage)]
public sealed record RetryWebhookDeliveryCommand(Guid Id, Guid DeliveryId) : ICommand<Result>;
