using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.CloseAppeal;

/// <summary>
/// <c>POST /api/v1/appeals/{id}/closing</c>.
/// </summary>
internal sealed class CloseAppealEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/closing", HandleAsync)
            .RequirePermission(Permissions.Appeals.Manage)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Closes an appeal with its outcome.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="body">What the user entered.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        AppealClosingRequestDto body,
        IRequestHandler<CloseAppealCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CloseAppealCommand(id, body.Outcome!.Value, body.AnsweredOn, body.Note, body.Revision!.Value, body.AnsweredTime), cancellationToken)).ToNoContent();
}
