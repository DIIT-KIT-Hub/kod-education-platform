using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Events;

namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// Delivers outbox messages to the handlers of their events (scoped): right after the request that wrote them
/// succeeded, and in the rounds of <see cref="OutboxDispatcher"/>. Every handler that had a message gets an inbox row in
/// the same save as the message's new state, so a second delivery runs only the handlers that did not have it; a
/// failing handler's unsaved changes are dropped and the message is tried again later.
/// </summary>
/// <param name="provider">The scope's services (the handlers, the database contexts).</param>
/// <param name="ledger">The messages the request wrote.</param>
/// <param name="organization">The scope's organization.</param>
/// <param name="delivered">Names the message whose handlers run (their writes elsewhere are keyed by it).</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class OutboxDelivery(IServiceProvider provider, OutboxLedger ledger, OrganizationContext organization, DeliveredMessage delivered, TimeProvider time, ILogger<OutboxDelivery> logger) : IIntegrationEventOutbox
{
    /// <summary>
    /// The handler contract and its method by event type.
    /// </summary>
    private static readonly ConcurrentDictionary<Type, (Type Contract, MethodInfo Handle)> Contracts = new();

    /// <inheritdoc />
    public async Task WriteAsync(IReadOnlyList<IIntegrationEvent> events, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(events);
        if (events.Count == 0)
        {
            return;
        }

        // Raised after the request's last save: written on their own, into the database of the request's organization.
        DbContext database = organization.Current is null ? provider.GetRequiredService<MasterDbContext>() : provider.GetRequiredService<OrganizationDbContext>();
        var now = time.GetUtcNow();
        var messages = events.Select(e => (Message: IntegrationEvents.ToMessage(e, now), Event: e)).ToList();
        foreach (var (message, _) in messages)
        {
            database.Add(message);
        }

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The change itself is saved: its reactions are lost, the request is not failed for them.
            LogWriteFailed(logger, string.Join(", ", messages.Select(static m => m.Message.Type).Distinct()), exception);
            foreach (var (message, _) in messages)
            {
                database.Entry(message).State = EntityState.Detached;
            }

            return;
        }

        foreach (var (message, integrationEvent) in messages)
        {
            ledger.Add(database, message, integrationEvent);
        }
    }

    /// <inheritdoc />
    public async Task<bool> DeliverAsync(CancellationToken cancellationToken)
    {
        var written = ledger.Take();
        if (written.Count == 0)
        {
            return false;
        }

        foreach (var group in written.GroupBy(static w => w.Database))
        {
            try
            {
                // A save inside a transaction that was rolled back afterwards wrote nothing: deliver only what is stored.
                var ids = group.Select(static w => w.Message.Id).ToList();
                var stored = (await group.Key.Set<OutboxMessage>().AsNoTracking().Where(m => ids.Contains(m.Id)).Select(static m => m.Id).ToListAsync(cancellationToken)).ToHashSet();
                foreach (var (_, message, _) in group.Where(w => !stored.Contains(w.Message.Id)))
                {
                    group.Key.Entry(message).State = EntityState.Detached;
                }

                await ProcessAsync(group.Key, [.. group.Where(w => stored.Contains(w.Message.Id)).Select(static w => (w.Message, (IIntegrationEvent?)w.Event))], cancellationToken);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // The change is saved and so are its messages: the dispatcher delivers what this delivery could not.
                LogDeliveryFailed(logger, exception);
                foreach (var (_, message, _) in group)
                {
                    group.Key.Entry(message).State = EntityState.Detached;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Runs the handlers of messages of one database and saves their new state with the inbox rows.
    /// </summary>
    /// <param name="database">The database of the messages (tracking them).</param>
    /// <param name="messages">The messages with their events (<see langword="null"/>: read from the payload here, where a
    /// payload that cannot be read counts as a failed attempt like a failing handler).</param>
    /// <param name="cancellationToken">The cancellation token of the handlers.</param>
    /// <returns>The messages every handler had.</returns>
    public async Task<int> ProcessAsync(DbContext database, IReadOnlyList<(OutboxMessage Message, IIntegrationEvent? Event)> messages, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(messages);
        if (messages.Count == 0)
        {
            return 0;
        }

        var ids = messages.Select(static m => m.Message.Id).ToList();
        var done = (await database.Set<InboxMessage>().AsNoTracking().Where(i => ids.Contains(i.MessageId)).Select(static i => new { i.MessageId, i.Handler }).ToListAsync(cancellationToken))
            .Select(static i => (i.MessageId, i.Handler))
            .ToHashSet();
        var processed = 0;
        foreach (var (message, known) in messages)
        {
            string? error;
            try
            {
                var integrationEvent = known ?? IntegrationEvents.Read(message);
                error = integrationEvent is null
                    ? $"Unknown integration event {message.Type}"
                    : await RunHandlersAsync(database, message, integrationEvent, done, cancellationToken);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // An unreadable payload or a handler that cannot be created (a dependency this scope cannot give): one
                // failed attempt of this message, never a round that stops at it.
                Forget(database);
                error = $"{exception.GetType().Name}: {exception.Message}";
            }

            var now = time.GetUtcNow();
            if (error is null)
            {
                message.Processed(now);
                processed++;
            }
            else if (message.Failed(now, error))
            {
                LogDead(logger, message.Type, message.Id, message.Attempts, error);
            }
            else
            {
                LogFailed(logger, message.Type, message.Id, message.Attempts, error);
            }
        }

        await database.SaveChangesAsync(CancellationToken.None);
        return processed;
    }

    /// <summary>
    /// Finds the handler contract of an event type and its method.
    /// </summary>
    /// <param name="eventType">The event type.</param>
    /// <returns>The contract and method.</returns>
    private static (Type Contract, MethodInfo Handle) ContractOf(Type eventType) =>
        Contracts.GetOrAdd(eventType, static type =>
        {
            var contract = typeof(IDomainEventHandler<>).MakeGenericType(type);
            return (contract, contract.GetMethod(nameof(IDomainEventHandler<IDomainEvent>.HandleAsync))!);
        });

    /// <summary>
    /// Drops the unsaved changes a failed handler left in a context (the outbox and inbox rows stay).
    /// </summary>
    /// <param name="database">The context.</param>
    private static void Forget(DbContext database)
    {
        foreach (var entry in database.ChangeTracker.Entries().Where(static e => e.Entity is not (OutboxMessage or InboxMessage)).ToList())
        {
            if (entry.State == EntityState.Added)
            {
                entry.State = EntityState.Detached;
            }
            else if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                entry.State = EntityState.Unchanged;
            }
        }
    }

    /// <summary>
    /// Logs a failed delivery that will be tried again.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="type">The event name.</param>
    /// <param name="id">The message.</param>
    /// <param name="attempts">The failed deliveries so far.</param>
    /// <param name="error">What failed.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox message {Type} {Id} failed (attempt {Attempts}): {Error}")]
    private static partial void LogFailed(ILogger logger, string type, Guid id, int attempts, string error);

    /// <summary>
    /// Logs integration events that could not be written (raised after the request's last save).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="events">The event names.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The integration events {Events} could not be written to the outbox")]
    private static partial void LogWriteFailed(ILogger logger, string events, Exception exception);

    /// <summary>
    /// Logs a delivery right after a request that failed as a whole (the dispatcher delivers its messages later).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The request's outbox messages were left to the dispatcher")]
    private static partial void LogDeliveryFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Logs a message given up.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="type">The event name.</param>
    /// <param name="id">The message.</param>
    /// <param name="attempts">The failed deliveries.</param>
    /// <param name="error">What failed last.</param>
    [LoggerMessage(Level = LogLevel.Critical, Message = "Outbox message {Type} {Id} is dead after {Attempts} attempts: {Error}")]
    private static partial void LogDead(ILogger logger, string type, Guid id, int attempts, string error);

    /// <summary>
    /// Runs the handlers of one message that did not have it yet.
    /// </summary>
    /// <param name="database">The database of the message (gets the inbox rows).</param>
    /// <param name="message">The message.</param>
    /// <param name="integrationEvent">Its event.</param>
    /// <param name="done">The handlers that had which message.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The first error, or <see langword="null"/> when every handler had it.</returns>
    private async Task<string?> RunHandlersAsync(DbContext database, OutboxMessage message, IIntegrationEvent integrationEvent, HashSet<(Guid MessageId, string Handler)> done, CancellationToken cancellationToken)
    {
        var (contract, handle) = ContractOf(integrationEvent.GetType());
        string? error = null;
        delivered.Id = message.Id;
        try
        {
            foreach (var handler in provider.GetServices(contract).OfType<object>())
            {
                var failure = await RunHandlerAsync(database, message, integrationEvent, handler, handle, done, cancellationToken);
                error ??= failure;
            }
        }
        finally
        {
            delivered.Id = null;
        }

        return error;
    }

    /// <summary>
    /// Runs one handler of a message unless it had it already.
    /// </summary>
    /// <param name="database">The database of the message (gets the inbox row).</param>
    /// <param name="message">The message.</param>
    /// <param name="integrationEvent">Its event.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="handle">The handler's method.</param>
    /// <param name="done">The handlers that had which message.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The error, or <see langword="null"/> when the handler had it.</returns>
    private async Task<string?> RunHandlerAsync(DbContext database, OutboxMessage message, IIntegrationEvent integrationEvent, object handler, MethodInfo handle, HashSet<(Guid MessageId, string Handler)> done, CancellationToken cancellationToken)
    {
        var name = handler.GetType().FullName ?? handler.GetType().Name;
        name = name.Length > InboxMessage.MaxHandlerLength ? name[..InboxMessage.MaxHandlerLength] : name;
        if (done.Contains((message.Id, name)))
        {
            return null;
        }

        try
        {
            await (Task)handle.Invoke(handler, [integrationEvent, cancellationToken])!;
            database.Add(new InboxMessage(message.Id, name, time.GetUtcNow()));
            done.Add((message.Id, name));
            return null;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            var inner = exception is TargetInvocationException { InnerException: { } cause } ? cause : exception;
            Forget(database);
            return $"{name}: {inner.GetType().Name}: {inner.Message}";
        }
    }
}
