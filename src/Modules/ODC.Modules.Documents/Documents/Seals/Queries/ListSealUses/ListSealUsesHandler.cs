using ODC.Modules.Documents.Documents.Seals.Dtos;
using ODC.Modules.Documents.Documents.Seals.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.Documents.Seals.Queries.ListSealUses;

/// <summary>
/// Reads a page of the journal.
/// </summary>
/// <param name="journal">The journal.</param>
internal sealed class ListSealUsesHandler(SealJournal journal) : IRequestHandler<ListSealUsesQuery, PagedResult<SealUseDto>>
{
    /// <inheritdoc />
    public async Task<PagedResult<SealUseDto>> HandleAsync(ListSealUsesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var uses = await journal.SelectAsync(request.From, request.To, request.UserId, cancellationToken);
        var page = await journal.Sort(uses, request).ToPagedResultAsync(request, cancellationToken);
        return new PagedResult<SealUseDto>(await journal.DescribeAsync(page.Items, cancellationToken), page.Page, page.PageSize, page.TotalCount);
    }
}
