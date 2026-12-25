using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.ChangeControl;

/// <summary>
/// <c>PUT /api/v1/resolutions/{id}/control</c>.
/// </summary>
internal sealed class ChangeControlEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/control", HandleAsync)
            .RequireRateLimiting(ResolutionRateLimitPolicies.Resolutions);

    /// <summary>
    /// Takes a resolution under control or off it.
    /// </summary>
    /// <param name="id">The resolution.</param>
    /// <param name="body">Whether its execution is watched, and why not.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        ResolutionControlRequestDto body,
        IRequestHandler<ChangeControlCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ChangeControlCommand(id, body.IsControlled!.Value, body.Revision!.Value, body.Reason), cancellationToken)).ToNoContent();
}
