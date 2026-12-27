using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.SetAsideAppeal;

/// <summary>
/// <c>POST /api/v1/appeals/{id}/set-aside</c>.
/// </summary>
internal sealed class SetAsideAppealEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/set-aside", HandleAsync)
            .RequirePermission(Permissions.Appeals.Manage)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Leaves an appeal without consideration as the head of the organization decided.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="body">What the user entered.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        AppealSettingAsideRequestDto body,
        IRequestHandler<SetAsideAppealCommand, Result> handler,
        CancellationToken cancellationToken)
    {
        var decision = new AppealSettingAside(body.Reason!.Value, body.DecidedBy, body.DecidedOn!.Value, body.InformedOn!.Value, body.Explanation, body.PreviousAppealId);
        return (await handler.HandleAsync(new SetAsideAppealCommand(id, decision, body.Revision!.Value), cancellationToken)).ToNoContent();
    }
}
