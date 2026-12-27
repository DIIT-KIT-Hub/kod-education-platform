using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.ListResolutions;

/// <summary>
/// Reads a page of resolutions.
/// </summary>
/// <param name="register">Finds them.</param>
/// <param name="rows">Describes them.</param>
internal sealed class ListResolutionsHandler(ResolutionRegister register, ResolutionRows rows) : IRequestHandler<ListResolutionsQuery, Result<PagedResult<ResolutionListItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<ResolutionListItemDto>>> HandleAsync(ListResolutionsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await register.FindAsync(request.Scope ?? ResolutionListScope.Assigned, request.State, request.Search, cancellationToken);
        var page = await register.Sort(found, request).ToPagedResultAsync(request, cancellationToken);
        return new PagedResult<ResolutionListItemDto>(await rows.DescribeAsync(page.Items, cancellationToken), page.Page, page.PageSize, page.TotalCount);
    }
}
