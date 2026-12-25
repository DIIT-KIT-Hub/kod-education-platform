using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.CancelResolution;

/// <summary>
/// <c>POST /api/v1/resolutions/{id}/cancellation</c>.
/// </summary>
internal sealed class CancelResolutionEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/cancellation", HandleAsync)
            .RequireRateLimiting(ResolutionRateLimitPolicies.Resolutions);

    /// <summary>
    /// Calls a resolution off once nothing under it is open.
    /// </summary>
    /// <param name="id">The resolution.</param>
    /// <param name="body">The reason.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        ResolutionCancelRequestDto body,
        IRequestHandler<CancelResolutionCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CancelResolutionCommand(id, body.Reason, body.Revision!.Value), cancellationToken)).ToNoContent();
}
