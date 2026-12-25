using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.UnlinkAppealAnswer;

/// <summary>
/// <c>DELETE /api/v1/appeals/{id}/answer</c>.
/// </summary>
internal sealed class UnlinkAppealAnswerEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}/answer", HandleAsync)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Takes the chosen answer off.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="revision">The revision the user was shown; none is a stale one.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        int? revision,
        IRequestHandler<UnlinkAppealAnswerCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UnlinkAppealAnswerCommand(id, revision ?? 0), cancellationToken)).ToNoContent();
}
