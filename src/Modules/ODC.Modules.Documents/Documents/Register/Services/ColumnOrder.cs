using System.Linq.Expressions;

namespace ODC.Modules.Documents.Documents.Register.Services;

/// <summary>
/// The order of a grid by a column whose value a row may lack.
/// </summary>
internal static class ColumnOrder
{
    /// <param name="rows">The rows.</param>
    /// <typeparam name="T">The type of a row.</typeparam>
    extension<T>(IQueryable<T> rows)
    {
        /// <summary>
        /// Applies an ascending or descending order by the given key; the rows without a value come last in both directions
        /// (PostgreSQL alone would put them first in a descending order).
        /// </summary>
        /// <typeparam name="TKey">The type of the key, one that may be <see langword="null"/>.</typeparam>
        /// <param name="key">The key.</param>
        /// <param name="descending">Whether to sort descending.</param>
        /// <returns>The ordered query.</returns>
        public IOrderedQueryable<T> OrderByColumn<TKey>(Expression<Func<T, TKey>> key, bool descending)
        {
            var isEmpty = Expression.Lambda<Func<T, bool>>(Expression.Equal(key.Body, Expression.Constant(null, typeof(TKey))), key.Parameters);
            var filled = rows.OrderBy(isEmpty);
            return descending ? filled.ThenByDescending(key) : filled.ThenBy(key);
        }
    }
}
