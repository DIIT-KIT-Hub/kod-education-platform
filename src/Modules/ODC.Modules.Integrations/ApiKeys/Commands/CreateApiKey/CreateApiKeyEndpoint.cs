using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.ApiKeys.Dtos;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.ApiKeys.Commands.CreateApiKey;

/// <summary>
/// <c>POST /api/v1/integrations/api-keys</c>.
/// </summary>
internal sealed class CreateApiKeyEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Integrations.Use)
            .RequireRateLimiting(IntegrationRateLimitPolicies.Changes);

    /// <summary>
    /// Creates an API key in this organization (needs a fresh confirmation with the second factor).
    /// </summary>
    /// <param name="body">The key.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key itself, shown this once.</returns>
    private static async Task<Results<Ok<CreatedApiKeyDto>, ProblemHttpResult>> HandleAsync(
        ApiKeyRequestDto body,
        IRequestHandler<CreateApiKeyCommand, Result<CreatedApiKeyDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateApiKeyCommand(body.Name, body.Scopes, body.LifetimeDays!.Value), cancellationToken)).ToOk();
}
