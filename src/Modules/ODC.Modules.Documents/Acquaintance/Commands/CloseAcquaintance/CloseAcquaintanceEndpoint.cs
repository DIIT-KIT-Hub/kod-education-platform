using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Commands.CloseAcquaintance;

/// <summary>
/// <c>POST /api/v1/documents/{id}/acquaintance/rounds/{roundId}/closure</c>.
/// </summary>
internal sealed class CloseAcquaintanceEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/acquaintance/rounds/{roundId:guid}/closure", HandleAsync)
            .RequireRateLimiting(AcquaintanceRateLimitPolicies.Acquaintance)
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint);

    /// <summary>
    /// Closes a round for good.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 409 <c>acquaintance_closed</c>.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid roundId,
        IRequestHandler<CloseAcquaintanceCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CloseAcquaintanceCommand(id, roundId), cancellationToken)).ToNoContent();
}
