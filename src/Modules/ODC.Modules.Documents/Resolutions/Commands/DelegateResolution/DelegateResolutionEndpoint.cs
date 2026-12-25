using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.DelegateResolution;

/// <summary>
/// <c>POST /api/v1/resolutions/{id}/delegations</c>.
/// </summary>
internal sealed class DelegateResolutionEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/delegations", HandleAsync)
            .RequireRateLimiting(ResolutionRateLimitPolicies.Resolutions);

    /// <summary>
    /// Writes a resolution under the one the user is responsible for; its last day is not after that one's.
    /// </summary>
    /// <param name="id">The resolution above.</param>
    /// <param name="body">What is asked, by when and of whom.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the identifier of the new resolution.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        ResolutionRequestDto body,
        IRequestHandler<DelegateResolutionCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DelegateResolutionCommand(id, body.ToDraft()), cancellationToken)).ToCreated(created => $"{ApiRoutes.Root}/resolutions/{created}");
}
