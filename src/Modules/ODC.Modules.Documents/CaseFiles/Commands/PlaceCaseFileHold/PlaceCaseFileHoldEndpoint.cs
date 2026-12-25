using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.CaseFiles.Dtos;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.PlaceCaseFileHold;

/// <summary>
/// <c>POST /api/v1/case-files/{id}/holds</c>.
/// </summary>
internal sealed class PlaceCaseFileHoldEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/holds", HandleAsync)
            .RequirePermission(Permissions.Documents.Destroy)
            .RequireRateLimiting(CaseFileRateLimitPolicies.CaseFiles);

    /// <summary>
    /// Places a legal hold on a case: no act destroys it until the hold is lifted.
    /// </summary>
    /// <param name="id">The case.</param>
    /// <param name="body">The reason.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        LegalHoldRequestDto body,
        IRequestHandler<PlaceCaseFileHoldCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new PlaceCaseFileHoldCommand(id, body.Reason), cancellationToken)).ToNoContent();
}
