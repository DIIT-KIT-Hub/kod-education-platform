using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.SearchAppeals;

/// <summary>
/// Reads a page of the appeals. A guest finds none.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
/// <param name="register">Finds the appeals.</param>
/// <param name="names">Describes them.</param>
internal sealed class SearchAppealsHandler(AppealDesk desk, AppealRegister register, AppealNames names)
    : IRequestHandler<SearchAppealsQuery, Result<PagedResult<AppealListItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<AppealListItemDto>>> HandleAsync(SearchAppealsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var paging = new PageRequest { Page = request.Filter.Page, PageSize = request.Filter.PageSize };
        if (await desk.GetReaderAsync(cancellationToken) is not { } reader)
        {
            return PagedResult<AppealListItemDto>.Empty(paging);
        }

        var page = await (await register.FindAsync(reader, request.Filter, cancellationToken)).ToPagedResultAsync(paging, cancellationToken);
        return new PagedResult<AppealListItemDto>(await names.DescribeAsync(reader, page.Items, cancellationToken), page.Page, page.PageSize, page.TotalCount);
    }
}
