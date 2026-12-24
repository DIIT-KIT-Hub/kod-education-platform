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

        return await db.WebhookDeliveries.AsNoTracking()
            .Where(d => d.SubscriptionId == request.Id)
            .OrderByDescending(static d => d.CreatedAt)
            .ThenBy(static d => d.Id)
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
}
