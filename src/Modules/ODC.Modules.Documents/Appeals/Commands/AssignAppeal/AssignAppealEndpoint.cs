using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.AssignAppeal;

/// <summary>
/// <c>PUT /api/v1/appeals/{id}/assignment</c>.
/// </summary>
internal sealed class AssignAppealEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/assignment", HandleAsync)
            .RequirePermission(Permissions.Appeals.Manage)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Gives an appeal to a unit and a person (400 <c>appeal_executor</c>).
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="body">What the user entered.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        AppealAssignmentRequestDto body,
        IRequestHandler<AssignAppealCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new AssignAppealCommand(id, body.UnitId!.Value, body.ExecutorId, body.IsControlled == true, body.Note, body.Revision!.Value), cancellationToken)).ToNoContent();
}
