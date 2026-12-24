using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.DocumentTypes.Queries.ListManagedDocumentTypes;

/// <summary>
/// <c>GET /api/v1/document-types/all</c>.
/// </summary>
internal sealed class ListManagedDocumentTypesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("all", HandleAsync)
            .RequirePermission(Permissions.Documents.ManageTypes);

    /// <summary>
    /// Lists every type of documents with its numbering and use, for its administrators.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The types in their order.</returns>
    private static async Task<Ok<IReadOnlyList<DocumentTypeDto>>> HandleAsync(
        IRequestHandler<ListManagedDocumentTypesQuery, IReadOnlyList<DocumentTypeDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListManagedDocumentTypesQuery(), cancellationToken));
}
