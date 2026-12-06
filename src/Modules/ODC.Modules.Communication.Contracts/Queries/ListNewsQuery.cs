using ODC.Modules.Communication.Contracts.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Contracts.Queries;

/// <summary>
/// Paging and filter parameters of the news list.
/// </summary>
[RequirePermission(Permissions.News.View)]
public sealed record ListNewsQuery : PageRequest, IQuery<Result<PagedResult<NewsListItemDto>>>
{
    /// <summary>
    /// Gets the category filter.
    /// </summary>
    public NewsCategory? Category { get; init; }

    /// <summary>
    /// Gets a value indicating whether drafts are included (news managers: the articles they manage).
    /// </summary>
    public bool? IncludeDrafts { get; init; }
}
