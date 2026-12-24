using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Packages.Commands.RemoveAnnex;

/// <summary>
/// <c>DELETE /api/v1/documents/{id}/annexes/{annexId}</c>.
/// </summary>
internal sealed class RemoveAnnexEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}/annexes/{annexId:guid}", HandleAsync)
            .RequirePermission(Permissions.Documents.Create)
            .RequireRateLimiting(DocumentCardRateLimitPolicies.DocumentAnnexes);

    /// <summary>
    /// Removes an annex (author only). It is deleted with its file; one somebody has ever signed becomes a document of its
    /// own instead, so the signatures stay.
    /// </summary>
    /// <param name="id">The main document.</param>
    /// <param name="annexId">The annex.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid annexId,
        IRequestHandler<RemoveAnnexCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RemoveAnnexCommand(id, annexId), cancellationToken)).ToNoContent();
}
