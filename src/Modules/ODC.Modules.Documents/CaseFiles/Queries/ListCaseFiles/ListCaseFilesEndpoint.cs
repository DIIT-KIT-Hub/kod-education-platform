using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.CaseFiles.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListCaseFiles;

/// <summary>
/// <c>GET /api/v1/case-files</c>.
/// </summary>
internal sealed class ListCaseFilesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the cases of the organizations the user works in.
    /// </summary>
    /// <param name="query">The filters and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Ok<PagedResult<CaseFileListItemDto>>> HandleAsync(
        [AsParameters] ListCaseFilesQuery query,
        IRequestHandler<ListCaseFilesQuery, PagedResult<CaseFileListItemDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(query, cancellationToken));
}
