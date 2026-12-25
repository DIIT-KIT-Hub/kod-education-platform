using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Packs.Queries.ListDocumentPacks;

/// <summary>
/// <c>GET /api/v1/document-packs</c>.
/// </summary>
internal sealed class ListDocumentPacksEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Documents.ManageTypes);

    /// <summary>
    /// Lists the ready-made packs of document types and whether they are installed.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The packs.</returns>
    private static async Task<Ok<IReadOnlyList<DocumentPackDto>>> HandleAsync(
        IRequestHandler<ListDocumentPacksQuery, IReadOnlyList<DocumentPackDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListDocumentPacksQuery(), cancellationToken));
}
