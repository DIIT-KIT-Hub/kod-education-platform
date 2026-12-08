using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace ODC.Platform.Infrastructure.Persistence.Contexts;

/// <summary>
/// Reads an object with several collections (a document with its signers, signatures and annulled signatures, a member
/// with its positions and permissions). One joined query repeats every row of one collection for every row of the
/// others (the product of their sizes), so such a read goes as one statement per collection (a split query); to keep
/// the parts of one graph from coming from different moments, the statements run in one repeatable-read transaction.
/// Everything else is read as a single query (the default of the contexts).
/// </summary>
public static class SplitReads
{
    /// <param name="context">The context the query belongs to.</param>
    extension(DbContext context)
    {
        /// <summary>
        /// Reads the first entity that matches, with its collections, one statement per collection and all of them in
        /// one snapshot of the database.
        /// </summary>
        /// <typeparam name="TEntity">The entity type.</typeparam>
        /// <param name="query">The query with its includes.</param>
        /// <param name="predicate">The condition.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The entity, or <see langword="null"/>.</returns>
        public Task<TEntity?> FirstOrDefaultSplitAsync<TEntity>(IQueryable<TEntity> query, Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken)
            where TEntity : class
        {
            ArgumentNullException.ThrowIfNull(query);
            ArgumentNullException.ThrowIfNull(predicate);
            return ModelRules.InSnapshotAsync(context, ct => query.AsSplitQuery().FirstOrDefaultAsync(predicate, ct), cancellationToken);
        }
    }
}
