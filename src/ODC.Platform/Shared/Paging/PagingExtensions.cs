using Microsoft.EntityFrameworkCore;
using ODC.SharedKernel.Paging;

namespace ODC.Platform.Shared.Paging;

/// <summary>
/// EF Core helpers that turn an <see cref="IQueryable{T}"/> into a <see cref="PagedResult{T}"/>.
/// </summary>
public static class PagingExtensions
{
    /// <param name="query">The filtered and ordered query.</param>
    /// <typeparam name="T">The item type.</typeparam>
    extension<T>(IQueryable<T> query)
    {
        /// <summary>
        /// Executes the query for a single page. When the requested page is beyond the end, the last page is returned.
        /// </summary>
        /// <param name="request">The paging parameters.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The page.</returns>
        public async Task<PagedResult<T>> ToPagedResultAsync(PageRequest request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);

            var total = await query.CountAsync(cancellationToken);
            if (total == 0)
            {
                return PagedResult<T>.Empty(request);
            }

            var lastPage = (int)Math.Ceiling(total / (double)request.CurrentPageSize);
            var page = Math.Min(request.CurrentPage, lastPage);
            var items = await query
                .Skip((page - 1) * request.CurrentPageSize)
                .Take(request.CurrentPageSize)
                .ToListAsync(cancellationToken);

            return new PagedResult<T>(items, page, request.CurrentPageSize, total);
        }

        /// <summary>
        /// Applies an ascending or descending order by the given key.
        /// </summary>
        /// <typeparam name="TKey">The key type.</typeparam>
        /// <param name="keySelector">The key selector.</param>
        /// <param name="descending">Whether to sort descending.</param>
        /// <returns>The ordered query.</returns>
        public IOrderedQueryable<T> OrderByDirection<TKey>(System.Linq.Expressions.Expression<Func<T, TKey>> keySelector, bool descending)
            => descending ? query.OrderByDescending(keySelector) : query.OrderBy(keySelector);
    }

    /// <param name="ordered">The ordered query of entities.</param>
    /// <typeparam name="T">The entity type (with a <c>Guid Id</c>).</typeparam>
    extension<T>(IOrderedQueryable<T> ordered)
    {
        /// <summary>
        /// Breaks ties of the sort keys by the identifier: rows with equal keys keep one order from page to page, so no
        /// row shows on two pages and none on neither. Every paged list ends its order with it.
        /// </summary>
        /// <returns>The ordered query.</returns>
        public IOrderedQueryable<T> ThenById() => ordered.ThenBy(static e => EF.Property<Guid>(e!, "Id"));
    }
}
