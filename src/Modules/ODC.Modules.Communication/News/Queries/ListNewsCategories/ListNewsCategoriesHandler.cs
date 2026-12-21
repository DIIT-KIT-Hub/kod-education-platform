using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Queries.ListNewsCategories;

/// <summary>
/// Reads the categories of the news.
/// </summary>
/// <param name="db">The master database.</param>
internal sealed class ListNewsCategoriesHandler(MasterDbContext db) : IRequestHandler<ListNewsCategoriesQuery, Result<IReadOnlyList<NewsCategoryDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<NewsCategoryDto>>> HandleAsync(ListNewsCategoriesQuery request, CancellationToken cancellationToken)
    {
        var categories = await db.Set<NewsCategory>().AsNoTracking().OrderBy(static c => c.SortOrder).ThenBy(static c => c.Id).ToListAsync(cancellationToken);
        return categories.Select(NewsService.Describe).ToList();
    }
}
