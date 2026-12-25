using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.ReopenAppeal;

/// <summary>
/// <c>POST /api/v1/appeals/{id}/reopening</c>.
/// </summary>
internal sealed class ReopenAppealEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/reopening", HandleAsync)
            .RequirePermission(Permissions.Appeals.Manage)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Takes an appeal back to work.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="body">What the user entered.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        AppealReopeningRequestDto body,
        IRequestHandler<ReopenAppealCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ReopenAppealCommand(id, body.Reason, body.Revision!.Value), cancellationToken)).ToNoContent();
}
