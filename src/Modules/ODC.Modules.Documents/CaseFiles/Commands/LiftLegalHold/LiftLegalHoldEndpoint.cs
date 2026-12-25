using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.LiftLegalHold;

/// <summary>
/// <c>DELETE /api/v1/legal-holds/{id}</c>.
/// </summary>
internal sealed class LiftLegalHoldEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}", HandleAsync)
            .RequirePermission(Permissions.Documents.Destroy)
            .RequireRateLimiting(CaseFileRateLimitPolicies.CaseFiles);

    /// <summary>
    /// Lifts a legal hold (403 <c>step_up_required</c> without a fresh confirmation).
    /// </summary>
    /// <param name="id">The hold.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<LiftLegalHoldCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new LiftLegalHoldCommand(id), cancellationToken)).ToNoContent();
}
