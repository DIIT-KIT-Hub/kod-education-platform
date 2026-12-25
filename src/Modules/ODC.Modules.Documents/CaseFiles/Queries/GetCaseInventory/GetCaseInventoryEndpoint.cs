using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Queries.GetCaseInventory;

/// <summary>
/// <c>GET /api/v1/case-files/{id}/inventory</c>.
/// </summary>
internal sealed class GetCaseInventoryEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/inventory", HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy);

    /// <summary>
    /// Lists every document of a case by number and date; the title only of those the user sees.
    /// </summary>
    /// <param name="id">The case.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="page">The page.</param>
    /// <param name="pageSize">The size of a page.</param>
    /// <returns>The lines of the page.</returns>
    private static async Task<Results<Ok<PagedResult<CaseInventoryItemDto>>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetCaseInventoryQuery, Result<PagedResult<CaseInventoryItemDto>>> handler,
        CancellationToken cancellationToken,
        int? page = null,
        int? pageSize = null)
        => (await handler.HandleAsync(new GetCaseInventoryQuery(id, new PageRequest { Page = page, PageSize = pageSize }), cancellationToken)).ToOk();
}
