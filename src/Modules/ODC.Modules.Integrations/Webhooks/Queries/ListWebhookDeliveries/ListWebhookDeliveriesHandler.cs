using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Modules.Integrations.Webhooks.Dtos;
using ODC.Modules.Integrations.Webhooks.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Webhooks.Queries.ListWebhookDeliveries;

/// <summary>
/// Reads a page of the log.
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class ListWebhookDeliveriesHandler(OrganizationDbContext db) : IRequestHandler<ListWebhookDeliveriesQuery, Result<PagedResult<WebhookDeliveryDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<WebhookDeliveryDto>>> HandleAsync(ListWebhookDeliveriesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await db.WebhookSubscriptions.AnyAsync(s => s.Id == request.Id, cancellationToken))
        {
            return Error.NotFound();
        }

        return await Order(db.WebhookDeliveries.AsNoTracking().Where(d => d.SubscriptionId == request.Id), request.Page)
            .ThenById()
            .ToPagedResultAsync(
                static rows => rows.Select(static d => new WebhookDeliveryDto(
                    d.Id,
                    d.EventType,
                    d.Status,
                    d.Attempts,
                    d.Status == WebhookDeliveryStatus.Pending ? d.NextAttemptAt : null,
                    d.LastAttemptAt,
                    d.LastStatusCode,
                    d.LastFailure,
                    d.CreatedAt,
                    d.FinishedAt)),
                request.Page,
                cancellationToken);
    }

    /// <summary>
    /// Orders the deliveries by a column of the log; newest first without one.
    /// </summary>
    /// <param name="deliveries">The deliveries.</param>
    /// <param name="page">The page with the order.</param>
    /// <returns>The ordered deliveries.</returns>
    private static IOrderedQueryable<WebhookDelivery> Order(IQueryable<WebhookDelivery> deliveries, PageRequest page) => page.SortBy switch
    {
        "event" => deliveries.OrderByDirection(static d => d.EventType, page.IsDescending).ThenByDescending(static d => d.CreatedAt),

        // The column keeps the names of the states: they are ordered as a delivery goes, waiting, delivered, given up.
        "status" => deliveries
            .OrderByDirection(static d => d.Status == WebhookDeliveryStatus.Pending ? 0 : d.Status == WebhookDeliveryStatus.Delivered ? 1 : 2, page.IsDescending)
            .ThenByDescending(static d => d.CreatedAt),
        "attempts" => deliveries.OrderByDirection(static d => d.Attempts, page.IsDescending).ThenByDescending(static d => d.CreatedAt),

        // A delivery nothing answered comes last either way (PostgreSQL puts nothing last only in an ascending order).
        "code" => page.IsDescending
            ? deliveries.OrderBy(static d => d.LastStatusCode == null).ThenByDescending(static d => d.LastStatusCode).ThenByDescending(static d => d.CreatedAt)
            : deliveries.OrderBy(static d => d.LastStatusCode).ThenByDescending(static d => d.CreatedAt),

        // The moment the log shows: the last attempt, before the first one when it was queued.
        "time" => deliveries.OrderByDirection(static d => d.LastAttemptAt ?? d.CreatedAt, page.IsDescending),
        _ => deliveries.OrderByDescending(static d => d.CreatedAt),
    };
}
