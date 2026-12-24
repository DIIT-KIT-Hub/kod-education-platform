using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Webhooks.Commands.DeleteWebhook;

/// <summary>
/// <c>DELETE /api/v1/integrations/webhooks/{id}</c>.
/// </summary>
internal sealed class DeleteWebhookEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}", HandleAsync);

    /// <summary>
    /// Deletes a webhook with its deliveries.
    /// </summary>
    /// <param name="id">The webhook.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204, or 404.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<DeleteWebhookCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteWebhookCommand(id), cancellationToken)).ToNoContent();
}
