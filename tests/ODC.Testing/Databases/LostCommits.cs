using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace ODC.Testing.Databases;

/// <summary>
/// Breaks the connection once around the commit of a transaction (an EF Core interceptor): after it, so the database holds the
/// change although its answer never came, or before it, so nothing was saved. The failure is a transient one, after which the
/// execution strategy of a context opened with <see cref="Retrying{TContext}"/> runs the operation again.
/// </summary>
/// <param name="isCommitted">Whether the change was committed before the connection broke.</param>
/// <param name="chooses">Which transaction it happens to, or <see langword="null"/> for the first one.</param>
public sealed class LostCommits(bool isCommitted = true, Func<DbContext, bool>? chooses = null) : DbTransactionInterceptor
{
    /// <summary>
    /// Gets how many commits were lost (one at most).
    /// </summary>
    public int Count { get; private set; }

    /// <summary>
    /// Makes the options of a context that runs a failed operation again, as the server's contexts do, and meets the lost commit.
    /// </summary>
    /// <typeparam name="TContext">The context.</typeparam>
    /// <param name="options">The options of the test database.</param>
    /// <returns>The options.</returns>
    public DbContextOptions<TContext> Retrying<TContext>(DbContextOptions<TContext> options)
        where TContext : DbContext
        => new DbContextOptionsBuilder<TContext>(options)
            .UseNpgsql(static npgsql => npgsql.EnableRetryOnFailure())
            .AddInterceptors(this)
            .Options;

    /// <inheritdoc />
    public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (!isCommitted)
        {
            Break(eventData.Context);
        }

        return ValueTask.FromResult(result);
    }

    /// <inheritdoc />
    public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (isCommitted)
        {
            Break(eventData.Context);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Fails like a broken connection, once.
    /// </summary>
    /// <param name="context">The context of the transaction.</param>
    private void Break(DbContext? context)
    {
        if (Count > 0 || context is null || chooses?.Invoke(context) == false)
        {
            return;
        }

        Count++;
        throw new NpgsqlException("The connection broke around the commit.", new IOException());
    }
}
