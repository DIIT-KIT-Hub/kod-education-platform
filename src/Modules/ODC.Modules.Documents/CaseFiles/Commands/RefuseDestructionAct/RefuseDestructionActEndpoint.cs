using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.RefuseDestructionAct;

/// <summary>
/// <c>POST /api/v1/destruction-acts/{id}/refusal</c>.
/// </summary>
internal sealed class RefuseDestructionActEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/refusal", HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy)
            .RequireRateLimiting(CaseFileRateLimitPolicies.DestructionActs);

    /// <summary>
    /// Refuses an act that waits for approval.
    /// </summary>
    /// <param name="id">The act.</param>
    /// <param name="body">The reason.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        DestructionRefusalRequestDto body,
        IRequestHandler<RefuseDestructionActCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RefuseDestructionActCommand(id, body.Reason), cancellationToken)).ToNoContent();
}
