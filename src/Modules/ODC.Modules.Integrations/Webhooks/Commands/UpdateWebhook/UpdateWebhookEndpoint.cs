using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Webhooks.Commands.UpdateWebhook;

/// <summary>
/// <c>PUT /api/v1/integrations/webhooks/{id}</c>.
/// </summary>
internal sealed class UpdateWebhookEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}", HandleAsync).RequireRateLimiting(IntegrationRateLimitPolicies.Changes);

    /// <summary>
    /// Changes a webhook (needs a fresh confirmation with the second factor).
    /// </summary>
    /// <param name="id">The webhook.</param>
    /// <param name="body">The webhook as it becomes.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204, 404, or 409 <c>concurrency</c> for another revision.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        UpdateWebhookRequestDto body,
        IRequestHandler<UpdateWebhookCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateWebhookCommand(id, body.Name, body.Url, body.Events, body.IsActive ?? true, body.Revision), cancellationToken)).ToNoContent();
}
