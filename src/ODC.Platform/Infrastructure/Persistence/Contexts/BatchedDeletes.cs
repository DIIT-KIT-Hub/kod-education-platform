using Microsoft.EntityFrameworkCore;

namespace ODC.Platform.Infrastructure.Persistence.Contexts;

/// <summary>
/// Deletes old rows a batch at a time: one statement over everything a retention removes after a long pause would hold its
/// row locks and its snapshot for minutes, keep vacuum from the other tables meanwhile and lose all its work at the role's
/// <c>statement_timeout</c>.
/// </summary>
public static class BatchedDeletes
{
    /// <summary>
    /// The rows one statement deletes.
    /// </summary>
    public const int DefaultSize = 5000;

    /// <param name="rows">The rows to delete, in the order of an index that finds them.</param>
    /// <typeparam name="T">The entity type.</typeparam>
    extension<T>(IOrderedQueryable<T> rows)
    {
        /// <summary>
        /// Deletes the rows, each batch in a statement and a transaction of its own.
        /// </summary>
        /// <param name="batchSize">The rows one statement deletes.</param>
        /// <param name="cancellationToken">The cancellation token (what the finished batches deleted stays deleted).</param>
        /// <returns>The number of deleted rows.</returns>
        public async Task<int> ExecuteDeleteInBatchesAsync(int batchSize, CancellationToken cancellationToken)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
            var total = 0;
            int deleted;
            do
            {
                deleted = await rows.Take(batchSize).ExecuteDeleteAsync(cancellationToken);
                total += deleted;
            }
            while (deleted == batchSize);

            return total;
        }
    }
}
