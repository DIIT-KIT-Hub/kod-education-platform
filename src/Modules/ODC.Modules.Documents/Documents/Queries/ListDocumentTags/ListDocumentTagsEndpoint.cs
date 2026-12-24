using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Documents.Queries.ListDocumentTags;

/// <summary>
/// <c>GET /api/v1/documents/tags</c>.
/// </summary>
internal sealed class ListDocumentTagsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("tags", HandleAsync);

    /// <summary>
    /// Suggests tags of the documents visible to the current user.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="term">The beginning of the tag.</param>
    /// <returns>The tags (at most twenty, the most used first).</returns>
    private static async Task<Ok<IReadOnlyList<string>>> HandleAsync(
        IRequestHandler<ListDocumentTagsQuery, IReadOnlyList<string>> handler,
        CancellationToken cancellationToken,
        string? term = null)
        => TypedResults.Ok(await handler.HandleAsync(new ListDocumentTagsQuery(term), cancellationToken));
}
