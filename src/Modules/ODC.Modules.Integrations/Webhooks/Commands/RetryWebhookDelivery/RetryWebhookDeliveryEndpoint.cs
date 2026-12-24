using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Webhooks.Commands.RetryWebhookDelivery;

/// <summary>
/// <c>POST /api/v1/integrations/webhooks/{id}/deliveries/{deliveryId}/retry</c>.
/// </summary>
internal sealed class RetryWebhookDeliveryEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/deliveries/{deliveryId:guid}/retry", HandleAsync).RequireRateLimiting(IntegrationRateLimitPolicies.Changes);

    /// <summary>
    /// Sends a delivery again.
    /// </summary>
    /// <param name="id">The webhook.</param>
    /// <param name="deliveryId">The delivery.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204, or 404.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid deliveryId,
        IRequestHandler<RetryWebhookDeliveryCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RetryWebhookDeliveryCommand(id, deliveryId), cancellationToken)).ToNoContent();
}
