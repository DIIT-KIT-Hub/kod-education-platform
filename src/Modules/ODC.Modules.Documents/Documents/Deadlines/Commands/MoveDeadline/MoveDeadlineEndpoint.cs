using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Deadlines.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Deadlines.Commands.MoveDeadline;

/// <summary>
/// <c>PUT /api/v1/documents/{id}/deadline</c>.
/// </summary>
internal sealed class MoveDeadlineEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/deadline", HandleAsync)
            .RequireRateLimiting(DeadlineRateLimitPolicies.DocumentDeadlines)
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage);

    /// <summary>
    /// Moves the deadline of the current stage, later or earlier (the author or a document manager).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">The new day, the reason and the stage that was shown.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        DeadlineRequestDto body,
        IRequestHandler<MoveDeadlineCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new MoveDeadlineCommand(id, body.Day!.Value, body.Reason, body.SubmittedAt!.Value, body.Stage!.Value), cancellationToken)).ToNoContent();
}
