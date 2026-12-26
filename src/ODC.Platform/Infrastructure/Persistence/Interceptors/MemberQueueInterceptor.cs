using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ODC.Platform.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Lets <see cref="MemberSync"/> write its rows of the queue as a transaction of the master commits. It stands apart from
/// it, and before <see cref="Auditing.AuditChainInterceptor"/>, because of the order of the locks: the lock of the audit
/// trail must be the last one a transaction takes, while <see cref="MemberSync"/> itself comes after the interceptors
/// whose work follows the save.
/// </summary>
/// <param name="members">Knows the accounts the transaction changed.</param>
internal sealed class MemberQueueInterceptor(MemberSync members) : IDbTransactionInterceptor
{
    /// <inheritdoc />
    public InterceptionResult TransactionCommitting(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result)
    {
        // EF Core's own synchronous commit (a synchronous save) waits on the same thread, like the audit chain.
        members.QueueAsync(transaction, CancellationToken.None).GetAwaiter().GetResult();
        return result;
    }

    /// <inheritdoc />
    public async ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        await members.QueueAsync(transaction, cancellationToken);
        return result;
    }
}
