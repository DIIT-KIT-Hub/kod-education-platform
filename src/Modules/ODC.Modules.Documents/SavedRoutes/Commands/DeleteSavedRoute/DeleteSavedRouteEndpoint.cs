using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.SavedRoutes.Commands.DeleteSavedRoute;

/// <summary>
/// <c>DELETE /api/v1/saved-routes/{id}</c>.
/// </summary>
internal sealed class DeleteSavedRouteEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}", HandleAsync);

    /// <summary>
    /// Deletes a saved route (one's own; a shared one needs <c>documents.routes</c>).
    /// </summary>
    /// <param name="id">The saved route.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<DeleteSavedRouteCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteSavedRouteCommand(id), cancellationToken)).ToNoContent();
}
