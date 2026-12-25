using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.MoveResolutionDue;

/// <summary>
/// <c>PUT /api/v1/resolutions/{id}/due</c>.
/// </summary>
internal sealed class MoveResolutionDueEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/due", HandleAsync)
            .RequireRateLimiting(ResolutionRateLimitPolicies.Resolutions);

    /// <summary>
    /// Moves the last day of a resolution, later or earlier.
    /// </summary>
    /// <param name="id">The resolution.</param>
    /// <param name="body">The new day and the reason.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        ResolutionDueRequestDto body,
        IRequestHandler<MoveResolutionDueCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new MoveResolutionDueCommand(id, body.Day, body.Reason, body.Revision!.Value, body.WorkingDays), cancellationToken)).ToNoContent();
}
