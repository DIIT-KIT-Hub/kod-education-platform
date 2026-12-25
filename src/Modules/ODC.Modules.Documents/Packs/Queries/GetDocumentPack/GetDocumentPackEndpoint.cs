using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Packs.Queries.GetDocumentPack;

/// <summary>
/// <c>GET /api/v1/document-packs/{id}</c>.
/// </summary>
internal sealed class GetDocumentPackEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id}", HandleAsync)
            .RequirePermission(Permissions.Documents.ManageTypes);

    /// <summary>
    /// Shows what installing a pack would create, what is there already and what would be left out.
    /// </summary>
    /// <param name="id">The pack.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The preview; 404 for a pack the cabinet does not offer.</returns>
    private static async Task<Results<Ok<DocumentPackPreviewDto>, ProblemHttpResult>> HandleAsync(
        string id,
        IRequestHandler<GetDocumentPackQuery, Result<DocumentPackPreviewDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentPackQuery(id), cancellationToken)).ToOk();
}
