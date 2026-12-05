using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Contracts;

/// <summary>
/// The news feed: everyone reads the published news of every organization; the management view (drafts included) lists
/// only the articles the user manages. Other modules send it too (the home page shows the latest news).
/// </summary>
public static class ListNews
{
    /// <summary>
    /// Paging and filter parameters of the news list.
    /// </summary>
    [RequirePermission(Permissions.News.View)]
    public sealed record Query : PageRequest, IQuery<Result<PagedResult<NewsListItem>>>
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
}
