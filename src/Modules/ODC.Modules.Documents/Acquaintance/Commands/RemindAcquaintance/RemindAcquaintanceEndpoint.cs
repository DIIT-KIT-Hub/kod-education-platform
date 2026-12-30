using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Commands.RemindAcquaintance;

/// <summary>
/// <c>POST /api/v1/documents/{id}/acquaintance/rounds/{roundId}/reminders</c>.
/// </summary>
internal sealed class RemindAcquaintanceEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/acquaintance/rounds/{roundId:guid}/reminders", HandleAsync)
            .RequireRateLimiting(AcquaintanceRateLimitPolicies.Acquaintance)
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint);

    /// <summary>
    /// Reminds whoever has not acknowledged the document yet.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 409 <c>acquaintance_reminded</c> when the people were reminded today, <c>acquaintance_closed</c>, <c>acquaintance_annulled</c>.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid roundId,
        IRequestHandler<RemindAcquaintanceCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RemindAcquaintanceCommand(id, roundId), cancellationToken)).ToNoContent();
}
