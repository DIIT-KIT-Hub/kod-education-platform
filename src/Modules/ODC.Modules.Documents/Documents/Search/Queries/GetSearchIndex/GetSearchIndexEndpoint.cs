using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Search.Queries.GetSearchIndex;

/// <summary>
/// <c>GET /api/v1/documents/search-index</c>.
/// </summary>
internal sealed class GetSearchIndexEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("search-index", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .RequirePermission(Permissions.Documents.Manage);

    /// <summary>
    /// Counts the files of the documents the user manages by what the search made of them.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The figures.</returns>
    private static async Task<Results<Ok<SearchIndexDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<GetSearchIndexQuery, Result<SearchIndexDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetSearchIndexQuery(), cancellationToken)).ToOk();
}
