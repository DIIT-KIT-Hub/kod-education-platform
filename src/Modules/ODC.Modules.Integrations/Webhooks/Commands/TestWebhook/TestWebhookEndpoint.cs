using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Webhooks.Commands.TestWebhook;

/// <summary>
/// <c>POST /api/v1/integrations/webhooks/{id}/test</c>.
/// </summary>
internal sealed class TestWebhookEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/test", HandleAsync).RequireRateLimiting(IntegrationRateLimitPolicies.Changes);

    /// <summary>
    /// Sends a test event; the log shows how it went.
    /// </summary>
    /// <param name="id">The webhook.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204, or 404.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<TestWebhookCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new TestWebhookCommand(id), cancellationToken)).ToNoContent();
}
