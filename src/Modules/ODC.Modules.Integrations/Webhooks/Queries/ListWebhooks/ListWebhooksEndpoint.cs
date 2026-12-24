using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.Webhooks.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Integrations.Webhooks.Queries.ListWebhooks;

/// <summary>
/// <c>GET /api/v1/integrations/webhooks</c>.
/// </summary>
internal sealed class ListWebhooksEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the webhooks of the organization, without their secrets.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The webhooks.</returns>
    private static async Task<Ok<IReadOnlyList<WebhookDto>>> HandleAsync(
        IRequestHandler<ListWebhooksQuery, IReadOnlyList<WebhookDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListWebhooksQuery(), cancellationToken));
}
