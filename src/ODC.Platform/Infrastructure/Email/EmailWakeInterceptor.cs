using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// Wakes the sender once a transaction of the master that wrote e-mails is committed (scoped, an interceptor of the
/// master context): a save inside a transaction of its caller is visible only after that commit, so a wake at the save
/// let the sender look too early and wait for its next round (<see cref="EmailOutbox"/> wakes at once a save that
/// committed on its own).
/// </summary>
/// <param name="queue">The sender's wake signal.</param>
internal sealed class EmailWakeInterceptor(EmailQueue queue) : DbTransactionInterceptor
{
    /// <summary>
    /// Gets or sets a value indicating whether a save of the open transaction wrote e-mails.
    /// </summary>
    public bool Pending { get; set; }

    /// <inheritdoc />
    public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) => Wake();

    /// <inheritdoc />
    public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Wake();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) => Pending = false;

    /// <inheritdoc />
    public override Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Pending = false;
        return Task.CompletedTask;
    }

    /// <summary>
    /// Wakes the sender when the committed transaction wrote e-mails.
    /// </summary>
    private void Wake()
    {
        if (Pending)
        {
            Pending = false;
            queue.Wake();
        }
    }
}
