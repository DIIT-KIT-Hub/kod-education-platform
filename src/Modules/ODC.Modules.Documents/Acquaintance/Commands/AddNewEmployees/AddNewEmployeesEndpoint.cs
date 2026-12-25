using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Commands.AddNewEmployees;

/// <summary>
/// <c>POST /api/v1/documents/{id}/acquaintance/rounds/{roundId}/recipients</c>.
/// </summary>
internal sealed class AddNewEmployeesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/acquaintance/rounds/{roundId:guid}/recipients", HandleAsync)
            .RequireRateLimiting(AcquaintanceRateLimitPolicies.Acquaintance)
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint);

    /// <summary>
    /// Adds whoever joined the units, positions and groups of the round since it began.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 400 when nobody joined; 409 <c>acquaintance_closed</c>.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid roundId,
        IRequestHandler<AddNewEmployeesCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new AddNewEmployeesCommand(id, roundId), cancellationToken)).ToNoContent();
}
