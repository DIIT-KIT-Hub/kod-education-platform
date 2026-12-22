using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// Takes every audit entry a save writes into its trail's chain (<see cref="AuditChain"/>) in the transaction that writes
/// it, right before its commit (scoped: one per request, for both databases; after <see cref="PendingAuditInterceptor"/>,
/// which adds the entries). A save that writes entries always runs in a transaction (EF Core would leave a single
/// statement without one), so the links commit with their entries or not at all: an entry outside the chain is a break.
/// The trail's lock is taken only at the commit — after every row lock the transaction holds, and nothing that holds it
/// waits for another lock — so writers of one trail line up for the moment of their commits only and never deadlock.
/// </summary>
/// <param name="keys">The key of the chains.</param>
/// <param name="organization">The organization of the scope (the trail of its database).</param>
internal sealed class AuditChainInterceptor(AuditChainKeys keys, OrganizationContext organization) : SaveChangesInterceptor, IDbTransactionInterceptor
{
    /// <summary>
    /// The entries each context saved and its transaction has not committed yet, with their trail.
    /// </summary>
    private readonly Dictionary<DbContext, Waiting> _waiting = [];

    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Collect(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Collect(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Settle(eventData.Context);
        return base.SavedChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Settle(eventData.Context);
        return base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Settle(eventData.Context);
        base.SaveChangesFailed(eventData);
    }

    /// <inheritdoc />
    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Settle(eventData.Context);
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    /// <inheritdoc />
    public override void SaveChangesCanceled(DbContextEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Settle(eventData.Context);
        base.SaveChangesCanceled(eventData);
    }

    /// <inheritdoc />
    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Settle(eventData.Context);
        return base.SaveChangesCanceledAsync(eventData, cancellationToken);
    }

    /// <inheritdoc />
    public InterceptionResult TransactionCommitting(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result)
    {
        ArgumentNullException.ThrowIfNull(eventData);

        // EF Core's own synchronous commit (a synchronous save): the chain waits on the same thread.
        ChainAsync(transaction, eventData.Context, CancellationToken.None).GetAwaiter().GetResult();
        return result;
    }

    /// <inheritdoc />
    public async ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        await ChainAsync(transaction, eventData.Context, cancellationToken);
        return result;
    }

    /// <inheritdoc />
    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Forget(eventData.Context);
    }

    /// <inheritdoc />
    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Forget(eventData.Context);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Remembers the entries a save adds and makes it run in a transaction.
    /// </summary>
    /// <param name="context">The saving context.</param>
    private void Collect(DbContext? context)
    {
        if (context is not (MasterDbContext or OrganizationDbContext))
        {
            return;
        }

        var added = context.ChangeTracker.Entries<AuditEntry>().Where(static e => e.State == EntityState.Added).Select(static e => e.Entity.Id).ToList();
        if (added.Count == 0)
        {
            return;
        }

        if (!_waiting.TryGetValue(context, out var waiting))
        {
            var trail = context is OrganizationDbContext ? AuditChain.TrailOf(organization.Require().Id) : AuditChain.PlatformTrail;
            _waiting[context] = waiting = new Waiting(trail);
        }

        waiting.Ids.UnionWith(added);

        // A single statement would commit without a transaction, and so without its link.
        if (context.Database.AutoTransactionBehavior == AutoTransactionBehavior.WhenNeeded)
        {
            context.Database.AutoTransactionBehavior = AutoTransactionBehavior.Always;
            waiting.Restore = true;
        }
    }

    /// <summary>
    /// Gives the context its own transaction behavior back after the save.
    /// </summary>
    /// <param name="context">The context.</param>
    private void Settle(DbContext? context)
    {
        if (context is not null && _waiting.TryGetValue(context, out var waiting) && waiting.Restore)
        {
            context.Database.AutoTransactionBehavior = AutoTransactionBehavior.WhenNeeded;
            waiting.Restore = false;
        }
    }

    /// <summary>
    /// Forgets what a committed transaction took into the chain (or did not write: a save whose transaction rolled back
    /// and was not made again).
    /// </summary>
    /// <param name="context">The context.</param>
    private void Forget(DbContext? context)
    {
        if (context is not null && _waiting.TryGetValue(context, out var waiting))
        {
            waiting.Ids.Clear();
        }
    }

    /// <summary>
    /// Writes the links of the transaction's entries before it commits.
    /// </summary>
    /// <param name="transaction">The committing transaction.</param>
    /// <param name="context">Its context.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task ChainAsync(DbTransaction transaction, DbContext? context, CancellationToken cancellationToken)
    {
        if (context is null || !_waiting.TryGetValue(context, out var waiting) || waiting.Ids.Count == 0)
        {
            return;
        }

        if (transaction is not NpgsqlTransaction { Connection: { } connection } npgsql)
        {
            throw new InvalidOperationException("The audit chain needs a PostgreSQL transaction.");
        }

        var key = await keys.GetAsync(cancellationToken);
        await AuditChain.AppendAsync(connection, npgsql, key, waiting.Trail, [.. waiting.Ids], cancellationToken);
    }

    /// <summary>
    /// The entries of a context waiting for their commit.
    /// </summary>
    /// <param name="trail">The trail of the context's database.</param>
    private sealed class Waiting(string trail)
    {
        /// <summary>
        /// Gets the trail.
        /// </summary>
        public string Trail { get; } = trail;

        /// <summary>
        /// Gets the entries.
        /// </summary>
        public HashSet<Guid> Ids { get; } = [];

        /// <summary>
        /// Gets or sets a value indicating whether the save changed the context's transaction behavior.
        /// </summary>
        public bool Restore { get; set; }
    }
}
