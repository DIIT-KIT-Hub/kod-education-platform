using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.DocumentTypes.Queries.ListDocumentTypes;

/// <summary>
/// <c>GET /api/v1/document-types</c>.
/// </summary>
internal sealed class ListDocumentTypesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the types of documents with their fields (a guest: the names of the types of the documents they see).
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The types in their order.</returns>
    private static async Task<Ok<IReadOnlyList<DocumentTypeOptionDto>>> HandleAsync(
        IRequestHandler<ListDocumentTypesQuery, IReadOnlyList<DocumentTypeOptionDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListDocumentTypesQuery(), cancellationToken));
}
