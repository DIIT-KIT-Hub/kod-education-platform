using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// The operator's tool for the dead outbox messages (operator command <c>outbox</c>, review R4-Q06): a message that
/// failed <see cref="OutboxMessage.MaxAttempts"/> times stays dead, its reactions never run and the health check turns
/// degraded, until the operator — once the cause is fixed — brings it back (<see cref="RetryAsync(Organization?, Guid?, CancellationToken)"/>:
/// no attempt counted, due at once, so a running dispatcher delivers it at its next sweep) or discards it
/// (<see cref="DiscardAsync(Organization?, Guid, CancellationToken)"/>, with the inbox rows of the handlers that had it).
/// A message brought back runs only the handlers that have not had it: their inbox rows live as long as the message
/// (review R4-W04). The lists name the event, the moments, the attempts
/// and the last error, never the payload (it may hold personal data). Every change is audited in the trail of the
/// database the message lives in (<see cref="AuditActions.OutboxRetried"/>, <see cref="AuditActions.OutboxDiscarded"/>),
/// in the same save.
/// </summary>
/// <param name="scopeFactory">Creates the scope of the master database.</param>
/// <param name="scopes">Runs work in an organization's database.</param>
/// <param name="time">The clock.</param>
public sealed class OutboxAdministration(IServiceScopeFactory scopeFactory, OrganizationScopes scopes, TimeProvider time)
{
    /// <summary>
    /// The name of the audit entries' author: the operator at the server's console.
    /// </summary>
    internal const string Operator = "outbox";

    /// <summary>
    /// Lists the dead messages of a database, oldest first.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the master database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The dead messages.</returns>
    public Task<IReadOnlyList<DeadOutboxMessage>> ListDeadAsync(Organization? organization, CancellationToken cancellationToken)
        => InDatabaseAsync(organization, database => ListDeadAsync(database, cancellationToken));

    /// <summary>
    /// Brings dead messages of a database back: one, or every one.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the master database.</param>
    /// <param name="id">The message, or <see langword="null"/> for every dead one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The messages brought back (none: no dead message of that identifier).</returns>
    public Task<IReadOnlyList<DeadOutboxMessage>> RetryAsync(Organization? organization, Guid? id, CancellationToken cancellationToken)
        => InDatabaseAsync(organization, database => RetryAsync(database, id, cancellationToken));

    /// <summary>
    /// Discards one dead message of a database for good (its reactions never run).
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the master database.</param>
    /// <param name="id">The message.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The message discarded, or <see langword="null"/> when no dead message has that identifier (a waiting or
    /// processed one is never discarded).</returns>
    public Task<DeadOutboxMessage?> DiscardAsync(Organization? organization, Guid id, CancellationToken cancellationToken)
        => InDatabaseAsync(organization, database => DiscardAsync(database, id, cancellationToken));

    /// <summary>
    /// Lists the dead messages of a database.
    /// </summary>
    /// <param name="database">The database's context.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The dead messages, oldest first.</returns>
    internal static async Task<IReadOnlyList<DeadOutboxMessage>> ListDeadAsync(DbContext database, CancellationToken cancellationToken)
    {
        var dead = await database.Set<OutboxMessage>().AsNoTracking()
            .Where(static m => m.DeadAt != null)
            .OrderBy(static m => m.OccurredAt)
            .ThenBy(static m => m.Id)
            .ToListAsync(cancellationToken);
        return [.. dead.Select(DeadOutboxMessage.Of)];
    }

    /// <summary>
    /// Brings dead messages of a database back and audits each in the same save.
    /// </summary>
    /// <param name="database">The database's context.</param>
    /// <param name="id">The message, or <see langword="null"/> for every dead one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The messages brought back, as they were.</returns>
    internal async Task<IReadOnlyList<DeadOutboxMessage>> RetryAsync(DbContext database, Guid? id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var dead = await database.Set<OutboxMessage>()
            .Where(m => m.DeadAt != null && (id == null || m.Id == id))
            .OrderBy(static m => m.OccurredAt)
            .ThenBy(static m => m.Id)
            .ToListAsync(cancellationToken);
        var now = time.GetUtcNow();
        List<DeadOutboxMessage> revived = [];
        foreach (var message in dead)
        {
            var before = DeadOutboxMessage.Of(message);
            if (message.Revive(now))
            {
                revived.Add(before);
                database.Add(Entry(now, AuditActions.OutboxRetried, before, string.Create(CultureInfo.InvariantCulture, $"{before.Type}: dead since {before.DeadAt:O} after {before.Attempts} attempts; due again at once")));
            }
        }

        if (revived.Count > 0)
        {
            await database.SaveChangesAsync(cancellationToken);
        }

        return revived;
    }

    /// <summary>
    /// Discards one dead message of a database with its inbox rows and audits it in the same save.
    /// </summary>
    /// <param name="database">The database's context.</param>
    /// <param name="id">The message.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The message discarded, or <see langword="null"/>.</returns>
    internal async Task<DeadOutboxMessage?> DiscardAsync(DbContext database, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        if (await database.Set<OutboxMessage>().FirstOrDefaultAsync(m => m.Id == id && m.DeadAt != null, cancellationToken) is not { } message)
        {
            return null;
        }

        var gone = DeadOutboxMessage.Of(message);
        database.Remove(message);
        database.RemoveRange(await database.Set<InboxMessage>().Where(i => i.MessageId == id).ToListAsync(cancellationToken));
        database.Add(Entry(time.GetUtcNow(), AuditActions.OutboxDiscarded, gone, string.Create(CultureInfo.InvariantCulture, $"{gone.Type}: dead since {gone.DeadAt:O} after {gone.Attempts} attempts; last error: {gone.Error}")));
        await database.SaveChangesAsync(cancellationToken);
        return gone;
    }

    /// <summary>
    /// The audit entry of a change of the operator's.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <param name="action">The action.</param>
    /// <param name="message">The message.</param>
    /// <param name="details">The details.</param>
    /// <returns>The entry.</returns>
    private static AuditEntry Entry(DateTimeOffset now, string action, DeadOutboxMessage message, string details)
        => new(now, action, null, Operator, nameof(OutboxMessage), message.Id.ToString(), details.Length <= 2000 ? details : details[..2000], null);

    /// <summary>
    /// Runs work on the outbox of a database: the master's in a scope of its own, an organization's in a scope of that
    /// organization (as the system).
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="organization">The organization, or <see langword="null"/> for the master database.</param>
    /// <param name="work">The work, given the database's context.</param>
    /// <returns>Its result.</returns>
    private async Task<T> InDatabaseAsync<T>(Organization? organization, Func<DbContext, Task<T>> work)
    {
        if (organization is not null)
        {
            return await scopes.RunAsync(organization, services => work(services.GetRequiredService<OrganizationDbContext>()));
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<MasterDbContext>());
    }
}
