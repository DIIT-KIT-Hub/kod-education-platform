using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.CancelDestructionAct;

/// <summary>
/// <c>POST /api/v1/destruction-acts/{id}/cancellation</c>.
/// </summary>
internal sealed class CancelDestructionActEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/cancellation", HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy)
            .RequireRateLimiting(CaseFileRateLimitPolicies.DestructionActs);

    /// <summary>
    /// Cancels an act before its execution.
    /// </summary>
    /// <param name="id">The act.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<CancelDestructionActCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CancelDestructionActCommand(id), cancellationToken)).ToNoContent();
}
