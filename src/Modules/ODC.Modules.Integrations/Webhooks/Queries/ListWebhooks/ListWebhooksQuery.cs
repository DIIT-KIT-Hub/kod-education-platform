using ODC.Modules.Integrations.Webhooks.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Webhooks.Queries.ListWebhooks;

/// <summary>
/// Lists the webhooks of the organization.
/// </summary>
[RequirePermission(Permissions.Integrations.Manage)]
public sealed record ListWebhooksQuery : IQuery<IReadOnlyList<WebhookDto>>;
