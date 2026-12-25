using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.ExecuteDestructionAct;

/// <summary>
/// <c>POST /api/v1/destruction-acts/{id}/execution</c>.
/// </summary>
internal sealed class ExecuteDestructionActEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/execution", HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy)
            .RequireRateLimiting(CaseFileRateLimitPolicies.DestructionActs);

    /// <summary>
    /// Begins to destroy the documents of an act with both approvals, within 30 days of them. It cannot be undone; the server goes on in the background (403 <c>step_up_required</c>, 409 <c>legal_hold</c>, 409 <c>destruction_act_changed</c>).
    /// </summary>
    /// <param name="id">The act.</param>
    /// <param name="body">The number typed by the user.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        DestructionExecutionRequestDto body,
        IRequestHandler<ExecuteDestructionActCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ExecuteDestructionActCommand(id, body.Number), cancellationToken)).ToNoContent();
}
