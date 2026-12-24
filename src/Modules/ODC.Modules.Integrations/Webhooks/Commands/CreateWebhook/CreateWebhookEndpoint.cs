using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Modules.Integrations.Webhooks.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Webhooks.Commands.CreateWebhook;

/// <summary>
/// <c>POST /api/v1/integrations/webhooks</c>.
/// </summary>
internal sealed class CreateWebhookEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync).RequireRateLimiting(IntegrationRateLimitPolicies.Changes);

    /// <summary>
    /// Sets up a webhook (needs a fresh confirmation with the second factor).
    /// </summary>
    /// <param name="body">The webhook.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signing secret, shown this once.</returns>
    private static async Task<Results<Ok<WebhookSecretDto>, ProblemHttpResult>> HandleAsync(
        WebhookRequestDto body,
        IRequestHandler<CreateWebhookCommand, Result<WebhookSecretDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateWebhookCommand(body.Name, body.Url, body.Events, body.IsActive ?? true), cancellationToken)).ToOk();
}
