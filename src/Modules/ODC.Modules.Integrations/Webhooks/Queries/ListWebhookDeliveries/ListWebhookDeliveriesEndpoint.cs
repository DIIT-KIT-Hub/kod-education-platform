using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.Webhooks.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Webhooks.Queries.ListWebhookDeliveries;

/// <summary>
/// <c>GET /api/v1/integrations/webhooks/{id}/deliveries</c>.
/// </summary>
internal sealed class ListWebhookDeliveriesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/deliveries", HandleAsync);

    /// <summary>
    /// Lists the deliveries of a webhook, newest first unless another order is asked for.
    /// </summary>
    /// <param name="id">The webhook.</param>
    /// <param name="page">The page and the order.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page, or 404.</returns>
    private static async Task<Results<Ok<PagedResult<WebhookDeliveryDto>>, ProblemHttpResult>> HandleAsync(
        Guid id,
        [AsParameters] PageRequest page,
        IRequestHandler<ListWebhookDeliveriesQuery, Result<PagedResult<WebhookDeliveryDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListWebhookDeliveriesQuery(id, page), cancellationToken)).ToOk();
}
