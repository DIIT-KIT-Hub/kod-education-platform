using ODC.Modules.Integrations.Webhooks.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Webhooks.Queries.ListWebhookDeliveries;

/// <summary>
/// Lists the deliveries of a webhook, newest first unless <see cref="PageRequest.SortBy"/> says otherwise (<c>event</c>,
/// <c>status</c>, <c>attempts</c>, <c>code</c>, <c>time</c>).
/// </summary>
/// <param name="Id">The webhook.</param>
/// <param name="Page">The page.</param>
[RequirePermission(Permissions.Integrations.Manage)]
public sealed record ListWebhookDeliveriesQuery(Guid Id, PageRequest Page) : IQuery<Result<PagedResult<WebhookDeliveryDto>>>;
