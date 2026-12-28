using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.SharedKernel.Events;

namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// Delivers outbox messages to the handlers of their events (scoped): right after the request that wrote them
/// succeeded, and in the rounds of <see cref="OutboxDispatcher"/>. The bookkeeping — the message's new state and an inbox
/// row per handler that had it — lives in a context of its own that holds nothing else (the dispatcher's, or a fresh
/// one for the request's messages), saved after every message; every handler runs in a scope of its own as the system
/// (<see cref="OrganizationScopes.RunAsServerAsync"/>), with the message's organization entered and its own database
/// contexts, so whatever a handler leaves behind — a failed save, a cleared change tracker — never touches the
/// bookkeeping or the other handlers. A second delivery runs only the handlers without an inbox row; a failed handler is
/// tried again later, a cancellation (the server stops) is no failed attempt. Every message is delivered in a span of its
/// own (<c>process {event}</c>, a consumer's) that continues the trace of the request that wrote it
/// (<see cref="OutboxMessage.TraceParent"/>), so the reactions' log lines and audit entries carry that request's trace
/// identifier, and its outcome is counted (<c>odc.outbox.deliveries</c>).
/// </summary>
/// <param name="provider">The scope's services.</param>
/// <param name="ledger">The messages the request wrote.</param>
/// <param name="organization">The scope's organization.</param>
/// <param name="delivered">The message whose reaction runs in this scope, and how deep it is nested.</param>
/// <param name="catalog">The handler classes of each event.</param>
/// <param name="schedule">When each database's outbox may have a message due.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
/// <param name="metrics">The cabinet's metrics (none in a container without them).</param>
/// <param name="status">What the readiness tells of the outbox (none in a container without it).</param>
internal sealed partial class OutboxDelivery(
    IServiceProvider provider,
    OutboxLedger ledger,
    OrganizationContext organization,
    DeliveredMessage delivered,
    EventHandlerCatalog catalog,
    OutboxSchedule schedule,
    TimeProvider time,
    ILogger<OutboxDelivery> logger,
    OdcMetrics? metrics = null,
    OutboxStatus? status = null) : IIntegrationEventOutbox
{
    /// <summary>
    /// How deep reactions to reactions are delivered at once; the messages of deeper ones wait for the dispatcher (a
    /// guard against a cycle of reactions).
    /// </summary>
    public const int MaxDepth = 3;

    /// <summary>
    /// The longest a request waits for the events raised after its last save to be written, every attempt included.
    /// </summary>
    private static readonly TimeSpan WriteLimit = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The pauses between the attempts to write them (the execution strategy tries a broken connection again besides).
    /// </summary>
    private static readonly TimeSpan[] WritePauses = [TimeSpan.FromMilliseconds(200), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3)];

    /// <summary>
    /// The handler method of each event type.
    /// </summary>
    private static readonly ConcurrentDictionary<Type, MethodInfo> Methods = new();

    /// <summary>
    /// Gets the factory of the reactions' scopes.
    /// </summary>
    private IServiceScopeFactory Scopes => provider.GetRequiredService<IServiceScopeFactory>();

    /// <inheritdoc />
    /// <remarks>
    /// The change that raised them is committed already, so a failure here has nothing to take back. The slices raise
    /// their events before the save, which writes both at once; what comes here are events raised by the reactions to
    /// local events, after it. They are written in a context of its own (whatever the request left in its own is not
    /// saved with them) and tried again within <see cref="WriteLimit"/>, whatever became of the request's time. What
    /// still cannot be written, a reaction to another message answers with a failure: that message is delivered again
    /// and raises them anew. A request cannot be failed — a person who sent it again would repeat a change that was made —,
    /// so its loss is told to the operator: a critical line naming the events, <c>odc.outbox.lost</c> and a readiness
    /// degraded for a day.
    /// </remarks>
    public async Task WriteAsync(IReadOnlyList<IIntegrationEvent> events, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(events);
        if (events.Count == 0)
        {
            return;
        }

        var now = time.GetUtcNow();
        var messages = IntegrationEventOrder.Sort(events).Select(e => (Message: IntegrationEvents.ToMessage(e, now, ledger.Batch), Event: e)).ToList();
        if (await StoreAsync([.. messages.Select(static m => m.Message)]) is { } failure)
        {
            var types = string.Join(", ", messages.Select(static m => m.Message.Type).Distinct(StringComparer.Ordinal));
            if (delivered.Depth > 0)
            {
                throw new InvalidOperationException($"The integration events {types} a reaction raised could not be written to the outbox.", failure);
            }

            foreach (var (message, _) in messages)
            {
                metrics?.RecordEventLost(message.Type);
            }

            status?.RecordLost(now, messages.Count);
            LogLost(logger, types, organization.Current?.Code ?? "platform", failure);
            return;
        }

        // Only which database it is matters from here on: the request's context never tracked them.
        DbContext database = organization.Current is null ? provider.GetRequiredService<MasterDbContext>() : provider.GetRequiredService<OrganizationDbContext>();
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

        // The request's context is done with them: the bookkeeping reads them again in a context of its own.
        foreach (var (database, message, _) in written)
        {
            database.Entry(message).State = EntityState.Detached;
        }

        if (delivered.Depth >= MaxDepth)
        {
            // A reaction to a reaction to a reaction: what it wrote is saved, and the dispatcher delivers it.
            LogTooDeep(logger, written.Count);
            return false;
        }

        foreach (var group in written.GroupBy(static w => w.Database is MasterDbContext))
        {
            var master = group.Key;
            var here = master ? null : organization.Require();
            var events = group.ToDictionary(static w => w.Message.Id, static w => w.Event);
            var order = group.Select(static w => w.Message.Id).ToList();
            try
            {
                await OrganizationScopes.RunAsServerAsync(Scopes, here, async services =>
                {
                    services.GetRequiredService<DeliveredMessage>().Depth = delivered.Depth;
                    DbContext bookkeeping = master ? services.GetRequiredService<MasterDbContext>() : services.GetRequiredService<OrganizationDbContext>();

                    // A save inside a transaction that was rolled back afterwards wrote nothing: only what is stored and
                    // still due is delivered.
                    var stored = await bookkeeping.Set<OutboxMessage>()
                        .Where(m => order.Contains(m.Id) && m.ProcessedAt == null && m.DeadAt == null)
                        .ToListAsync(cancellationToken);
                    var due = stored.OrderBy(m => order.IndexOf(m.Id)).Select(m => (m, (IIntegrationEvent?)events[m.Id])).ToList();
                    await services.GetRequiredService<OutboxDelivery>().ProcessAsync(bookkeeping, here, due, cancellationToken);
                });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The time of the reactions ran out or the server stops: the dispatcher delivers the rest.
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // The change is saved and so are its messages: the dispatcher delivers what this delivery could not.
                LogDeliveryFailed(logger, exception);
            }
        }

        return true;
    }

    /// <summary>
    /// Runs the handlers of messages of one database, each in a scope of its own, and saves the new state of every
    /// message with its inbox rows in the bookkeeping context.
    /// </summary>
    /// <param name="database">The bookkeeping context of the messages' database (tracking them; holds nothing else).</param>
    /// <param name="here">The organization of the database, or <see langword="null"/> for the master database.</param>
    /// <param name="messages">The messages with their events (<see langword="null"/>: read from the payload here, where a
    /// payload that cannot be read counts as a failed attempt like a failing handler).</param>
    /// <param name="cancellationToken">The cancellation token of the handlers: a cancellation stops the delivery and
    /// counts as no attempt.</param>
    /// <returns>The messages every handler had.</returns>
    public async Task<int> ProcessAsync(DbContext database, Organization? here, IReadOnlyList<(OutboxMessage Message, IIntegrationEvent? Event)> messages, CancellationToken cancellationToken)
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
        var key = here?.Id ?? OutboxSchedule.Master;
        var waiting = await FindWaitedForAsync(database, messages, ids, cancellationToken);
        var processed = 0;

        // The first messages of their batches before the others (a stable order: the rest keep theirs). What waits is
        // decided once, after the last of them: none of the rest changes it.
        var postponed = false;
        foreach (var (message, known) in messages.OrderBy(static m => m.Message.GoesFirst ? 0 : 1).ToList())
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (!message.GoesFirst && !postponed)
            {
                postponed = true;
                await PostponeAsync(database, key, messages.Select(static m => m.Message), waiting);
            }

            if (!message.GoesFirst && waiting.ContainsKey(message.Batch))
            {
                continue;
            }

            using var activity = StartDelivery(message, here);
            string? error;
            var interrupted = false;
            try
            {
                var integrationEvent = known ?? IntegrationEvents.Read(message);
                (error, interrupted) = integrationEvent is null
                    ? ($"Unknown integration event {message.Type}", false)
                    : await RunHandlersAsync(database, here, message, integrationEvent, done, cancellationToken);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // A payload that cannot be read: one failed attempt of this message, never a round that stops at it.
                error = $"{exception.GetType().Name}: {exception.Message}";
            }

            if (!interrupted)
            {
                var now = time.GetUtcNow();
                if (error is null)
                {
                    message.Processed(now);
                    processed++;
                    metrics?.RecordDelivery(message.Type, "processed");
                }
                else if (message.Failed(now, error))
                {
                    OdcTelemetry.Fail(activity, "dead");
                    metrics?.RecordDelivery(message.Type, "dead");
                    LogDead(logger, message.Type, message.Id, message.Attempts, error);
                }
                else
                {
                    OdcTelemetry.Fail(activity, "retried");
                    metrics?.RecordDelivery(message.Type, "retried");
                    LogFailed(logger, message.Type, message.Id, message.Attempts, error);
                    schedule.Expect(key, message.NextAttemptAt);
                    if (message.GoesFirst)
                    {
                        // The rest of its batch waits for its next attempt; a dead one keeps nothing waiting.
                        waiting[message.Batch] = message.NextAttemptAt;
                    }
                }
            }

            // The inbox rows of the handlers that had it are kept, interrupted or not.
            await database.SaveChangesAsync(CancellationToken.None);
            if (interrupted)
            {
                break;
            }
        }

        return processed;
    }

    /// <summary>
    /// Starts the span of a message's delivery: a child of the work that wrote it when its trace context was kept (else
    /// of the current work), named by the event, which is a bounded set (OpenTelemetry messaging conventions). The kept
    /// context is a remote parent: it came out of a row, perhaps of another process and a minute later, and the tracer
    /// gives no span at all to a child of a local parent that was not sampled, so with a sampling below 1 the log lines
    /// and audit entries of a late delivery named no trace (review R4-C06). Under a remote parent that was not sampled
    /// the span is not recorded either, but it exists and carries the trace's identifier.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="here">The organization of its database, or none.</param>
    /// <returns>The span, or null when nothing listens.</returns>
    private static Activity? StartDelivery(OutboxMessage message, Organization? here)
    {
        var activity = ActivityContext.TryParse(message.TraceParent, null, isRemote: true, out var parent)
            ? OdcTelemetry.Source.StartActivity($"process {message.Type}", ActivityKind.Consumer, parent)
            : OdcTelemetry.Source.StartActivity($"process {message.Type}", ActivityKind.Consumer);
        if (activity is { IsAllDataRequested: true })
        {
            activity.SetTag("messaging.system", "odc.outbox");
            activity.SetTag("messaging.operation.type", "process");
            activity.SetTag("messaging.destination.name", message.Type);
            activity.SetTag("messaging.message.id", message.Id.ToString());
            activity.SetTag("odc.outbox.attempts", message.Attempts);
            activity.SetTag(OdcTelemetry.Organization, here?.Code);
        }

        return activity;
    }

    /// <summary>
    /// Shortens a name to the column of the inbox.
    /// </summary>
    /// <param name="handler">The handler class.</param>
    /// <returns>Its name in the inbox.</returns>
    private static string InboxName(Type handler)
    {
        var name = handler.FullName ?? handler.Name;
        return name.Length > InboxMessage.MaxHandlerLength ? name[..InboxMessage.MaxHandlerLength] : name;
    }

    /// <summary>
    /// Finds the handler method of an event type.
    /// </summary>
    /// <param name="eventType">The event type.</param>
    /// <returns>The method of <see cref="IDomainEventHandler{TEvent}"/>.</returns>
    private static MethodInfo MethodOf(Type eventType) =>
        Methods.GetOrAdd(eventType, static type => typeof(IDomainEventHandler<>).MakeGenericType(type).GetMethod(nameof(IDomainEventHandler<IDomainEvent>.HandleAsync))!);

    /// <summary>
    /// Finds the first messages still due that other messages of the delivery wait for but that it does not deliver
    /// itself (not due yet: tried again later; the dispatcher took only part of a batch).
    /// </summary>
    /// <param name="database">The bookkeeping context.</param>
    /// <param name="messages">The messages of the delivery.</param>
    /// <param name="ids">Their identifiers.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>For each batch that waits, when its first message is tried next.</returns>
    private static async Task<Dictionary<Guid, DateTimeOffset>> FindWaitedForAsync(DbContext database, IReadOnlyList<(OutboxMessage Message, IIntegrationEvent? Event)> messages, List<Guid> ids, CancellationToken cancellationToken)
    {
        var batches = messages.Where(static m => !m.Message.GoesFirst).Select(static m => m.Message.Batch).Distinct().ToList();
        if (batches.Count == 0)
        {
            return [];
        }

        var firsts = await database.Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.GoesFirst && batches.Contains(m.Batch) && m.ProcessedAt == null && m.DeadAt == null && !ids.Contains(m.Id))
            .Select(static m => new { m.Batch, m.NextAttemptAt })
            .ToListAsync(cancellationToken);
        return firsts.GroupBy(static m => m.Batch).ToDictionary(static g => g.Key, static g => g.Max(static m => m.NextAttemptAt));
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
    /// Logs integration events that are lost: raised after the request's last save, they could not be written.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="events">The event names.</param>
    /// <param name="trail">The organization's code, or <c>platform</c>.</param>
    /// <param name="exception">The last failure.</param>
    [LoggerMessage(Level = LogLevel.Critical, Message = "The integration events {Events} of a saved change in {Trail} could not be written to the outbox and are lost: what reacts to them (notifications, webhooks, admissions) will not happen")]
    private static partial void LogLost(ILogger logger, string events, string trail, Exception exception);

    /// <summary>
    /// Logs an attempt to write integration events that is made again.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="attempt">The failed attempt.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Writing the integration events raised after a save failed (attempt {Attempt}); trying again")]
    private static partial void LogWriteAgain(ILogger logger, int attempt, Exception exception);

    /// <summary>
    /// Logs a delivery right after a request that failed as a whole (the dispatcher delivers its messages later).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The request's outbox messages were left to the dispatcher")]
    private static partial void LogDeliveryFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Logs messages of a reaction nested too deep, left to the dispatcher.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "{Count} outbox message(s) of a nested reaction were left to the dispatcher")]
    private static partial void LogTooDeep(ILogger logger, int count);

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
    /// Writes messages into the database of the scope's organization, or the master, each attempt in a scope of its own.
    /// </summary>
    /// <param name="messages">The messages.</param>
    /// <returns>The failure of the last attempt, or <see langword="null"/> once they are stored.</returns>
    private async Task<Exception?> StoreAsync(IReadOnlyList<OutboxMessage> messages)
    {
        var here = organization.Current;
        using var limit = new CancellationTokenSource(WriteLimit);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await OrganizationScopes.RunAsServerAsync(Scopes, here, async services =>
                {
                    DbContext database = here is null ? services.GetRequiredService<MasterDbContext>() : services.GetRequiredService<OrganizationDbContext>();

                    // An attempt whose connection broke at its commit may have written them all the same.
                    var ids = messages.Select(static m => m.Id).ToList();
                    var stored = attempt == 0
                        ? []
                        : await database.Set<OutboxMessage>().AsNoTracking().Where(m => ids.Contains(m.Id)).Select(static m => m.Id).ToListAsync(limit.Token);
                    database.AddRange(messages.Where(m => !stored.Contains(m.Id)));

                    // The save tells the dispatcher when to look (OutboxInterceptor).
                    await database.SaveChangesAsync(limit.Token);
                });
                return null;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                if (attempt >= WritePauses.Length || limit.IsCancellationRequested)
                {
                    return exception;
                }

                LogWriteAgain(logger, attempt + 1, exception);
                await Task.Delay(WritePauses[attempt], time, CancellationToken.None);
            }
        }
    }

    /// <summary>
    /// Postpones the messages that wait for the first one of their batch (an admission of guests still due) to the moment
    /// that one is tried again, no attempt counted (review R4-Q01) — all of them in one save (review R4-V07: a page of
    /// waiting messages took a save each, before anything else was delivered). A cancellation does not undo it.
    /// </summary>
    /// <param name="database">The bookkeeping context.</param>
    /// <param name="key">The database in the schedule.</param>
    /// <param name="messages">The messages of the delivery.</param>
    /// <param name="waiting">When the first message of each batch that waits is tried next.</param>
    /// <returns>A task.</returns>
    private async Task PostponeAsync(DbContext database, Guid key, IEnumerable<OutboxMessage> messages, Dictionary<Guid, DateTimeOffset> waiting)
    {
        var now = time.GetUtcNow();
        var any = false;
        foreach (var message in messages.Where(static m => !m.GoesFirst))
        {
            if (waiting.TryGetValue(message.Batch, out var until))
            {
                message.Postpone(until > now ? until : now);
                schedule.Expect(key, message.NextAttemptAt);
                any = true;
            }
        }

        if (any)
        {
            await database.SaveChangesAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// Runs the handlers of one message that did not have it yet, each in a scope of its own.
    /// </summary>
    /// <param name="database">The bookkeeping context (gets the inbox rows).</param>
    /// <param name="here">The organization of the message's database, or none.</param>
    /// <param name="message">The message.</param>
    /// <param name="integrationEvent">Its event.</param>
    /// <param name="done">The handlers that had which message.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The first error (<see langword="null"/> when every handler had it) and whether a cancellation stopped it.</returns>
    private async Task<(string? Error, bool Interrupted)> RunHandlersAsync(DbContext database, Organization? here, OutboxMessage message, IIntegrationEvent integrationEvent, HashSet<(Guid MessageId, string Handler)> done, CancellationToken cancellationToken)
    {
        var handle = MethodOf(integrationEvent.GetType());
        string? error = null;
        foreach (var handlerType in catalog.HandlersOf(integrationEvent.GetType()))
        {
            var name = InboxName(handlerType);
            if (done.Contains((message.Id, name)))
            {
                continue;
            }

            try
            {
                await OrganizationScopes.RunAsServerAsync(Scopes, here, async services =>
                {
                    var reaction = services.GetRequiredService<DeliveredMessage>();
                    reaction.Id = message.Id;
                    reaction.Depth = delivered.Depth + 1;
                    services.GetService<PendingAudit>()?.BeginReaction($"{message.Type} → {handlerType.Name}");

                    // Created here: a handler that cannot be created in this scope fails alone.
                    var handler = services.GetRequiredService(handlerType);
                    try
                    {
                        await (Task)handle.Invoke(handler, [integrationEvent, cancellationToken])!;
                    }
                    catch (TargetInvocationException invocation) when (invocation.InnerException is { } cause)
                    {
                        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cause).Throw();
                    }

                    // What the reaction raised in its turn (a chat's system note, a notification read).
                    await services.GetRequiredService<DomainEventDispatcher>().DeliverRaisedAsync(cancellationToken);
                });
                database.Add(new InboxMessage(message.Id, name, time.GetUtcNow()));
                done.Add((message.Id, name));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return (error, true);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                error ??= $"{name}: {exception.GetType().Name}: {exception.Message}";
            }
        }

        return (error, false);
    }
}
