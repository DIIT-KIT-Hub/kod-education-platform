using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Search.Commands.RebuildSearchIndex;

/// <summary>
/// <c>POST /api/v1/documents/search-index/rebuild</c>.
/// </summary>
internal sealed class RebuildSearchIndexEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("search-index/rebuild", HandleAsync)
            .RequireRateLimiting(SearchRateLimitPolicies.Rebuild)
            .RequirePermission(Permissions.Documents.Manage);

    /// <summary>
    /// Has the files of the documents the user manages read again in the background.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        IRequestHandler<RebuildSearchIndexCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RebuildSearchIndexCommand(), cancellationToken)).ToNoContent();
}
