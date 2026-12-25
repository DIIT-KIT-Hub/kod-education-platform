using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.ApproveDestructionAct;

/// <summary>
/// <c>POST /api/v1/destruction-acts/{id}/approvals</c>.
/// </summary>
internal sealed class ApproveDestructionActEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/approvals", HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy)
            .RequireRateLimiting(CaseFileRateLimitPolicies.DestructionActs);

    /// <summary>
    /// Approves an act as the expert commission or as the head: a person who neither prepared nor approved it (403 <c>step_up_required</c> without a fresh confirmation, 409 <c>legal_hold</c>).
    /// </summary>
    /// <param name="id">The act.</param>
    /// <param name="body">The capacity.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        DestructionApprovalRequestDto body,
        IRequestHandler<ApproveDestructionActCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ApproveDestructionActCommand(id, body.As!.Value), cancellationToken)).ToNoContent();
}
