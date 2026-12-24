using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Modules.Integrations.Webhooks.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Webhooks.Commands.RotateWebhookSecret;

/// <summary>
/// <c>POST /api/v1/integrations/webhooks/{id}/secret</c>.
/// </summary>
internal sealed class RotateWebhookSecretEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/secret", HandleAsync).RequireRateLimiting(IntegrationRateLimitPolicies.Changes);

    /// <summary>
    /// Gives a webhook a new signing secret (needs a fresh confirmation with the second factor).
    /// </summary>
    /// <param name="id">The webhook.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The secret, shown this once, or 404.</returns>
    private static async Task<Results<Ok<WebhookSecretDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<RotateWebhookSecretCommand, Result<WebhookSecretDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RotateWebhookSecretCommand(id), cancellationToken)).ToOk();
}
