using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.PlanAppealReturn;

/// <summary>
/// <c>PUT /api/v1/appeals/{id}/return-plan</c>.
/// </summary>
internal sealed class PlanAppealReturnEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/return-plan", HandleAsync)
            .RequirePermission(Permissions.Appeals.Manage)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Marks an appeal to be returned to its applicant, or takes the mark off.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="body">What the user entered.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        AppealReturnPlanRequestDto body,
        IRequestHandler<PlanAppealReturnCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new PlanAppealReturnCommand(id, body.Reason, body.Revision!.Value), cancellationToken)).ToNoContent();
}
