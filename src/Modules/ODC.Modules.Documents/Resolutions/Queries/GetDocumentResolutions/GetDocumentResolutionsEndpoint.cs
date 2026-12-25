using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.GetDocumentResolutions;

/// <summary>
/// <c>GET /api/v1/documents/{id}/resolutions</c>.
/// </summary>
internal sealed class GetDocumentResolutionsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Gets the resolutions on a document the user reads: all of them for whoever reads everything around it, else those that concern the user with everything under them.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The resolutions.</returns>
    private static async Task<Results<Ok<DocumentResolutionsDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetDocumentResolutionsQuery, Result<DocumentResolutionsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentResolutionsQuery(id), cancellationToken)).ToOk();
}
