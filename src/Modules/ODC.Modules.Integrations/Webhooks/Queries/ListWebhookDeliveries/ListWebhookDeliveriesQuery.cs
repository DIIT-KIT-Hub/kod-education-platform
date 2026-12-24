using ODC.Modules.Integrations.Webhooks.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Webhooks.Queries.ListWebhookDeliveries;

/// <summary>
/// Lists the deliveries of a webhook, newest first.
/// </summary>
/// <param name="Id">The webhook.</param>
/// <param name="Page">The page.</param>
[RequirePermission(Permissions.Integrations.Manage)]
public sealed record ListWebhookDeliveriesQuery(Guid Id, PageRequest Page) : IQuery<Result<PagedResult<WebhookDeliveryDto>>>;
