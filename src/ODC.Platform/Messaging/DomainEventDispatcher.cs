using System.Collections.Concurrent;
using System.Reflection;
using ODC.SharedKernel.Events;

namespace ODC.Platform.Messaging;

/// <summary>
/// Delivers domain events to their handlers, one after another in the request's scope (the handlers see the saved
/// state through the same database context). A failing handler is logged and the others still run.
/// </summary>
/// <param name="provider">The request's services.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class DomainEventDispatcher(IServiceProvider provider, ILogger<DomainEventDispatcher> logger)
{
    /// <summary>
    /// How many rounds of events raised by reactions are delivered before giving up (a guard against a cycle).
    /// </summary>
    private const int MaxRounds = 4;

    /// <summary>
    /// The open generic delivery method.
    /// </summary>
#pragma warning disable S3011 // The class's own private method, for the event types known only at run time.
    private static readonly MethodInfo DeliverMethod = typeof(DomainEventDispatcher).GetMethod(nameof(DeliverAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;
#pragma warning restore S3011

    /// <summary>
    /// The typed delivery of every event type, built once.
    /// </summary>
    private static readonly ConcurrentDictionary<Type, Func<DomainEventDispatcher, IDomainEvent, CancellationToken, Task>> Deliveries = new();

    /// <summary>
    /// Gets or sets how many requests of the scope are under way (more than one: a handler sent another request), so only
    /// the outermost one delivers the events (<see cref="DomainEventsDecorator{TRequest, TResponse}"/>).
    /// </summary>
    public int Depth { get; set; }

    /// <summary>
    /// Delivers everything raised in the scope so far, after its change was saved: the integration events go through
    /// the outbox (written, then delivered at once), the others to their handlers here; events the reactions raise are
    /// delivered too, for <see cref="MaxRounds"/> rounds at most (a guard against a cycle).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token of the reactions.</param>
    /// <returns>A task that completes when the reactions ran.</returns>
    public async Task DeliverRaisedAsync(CancellationToken cancellationToken)
    {
        var outbox = provider.GetRequiredService<IIntegrationEventOutbox>();
        for (var round = 0; round < MaxRounds; round++)
        {
            var events = IntegrationEventOrder.Sort(TakeRaised());
            await outbox.WriteAsync([.. events.OfType<IIntegrationEvent>()], cancellationToken);
            var delivered = await outbox.DeliverAsync(cancellationToken);
            var local = events.Where(static e => e is not IIntegrationEvent).ToList();
            if (local.Count == 0 && !delivered)
            {
                break;
            }

            await PublishAsync(local, cancellationToken);
        }
    }

    /// <summary>
    /// Takes the events waiting in every source of the scope (the database contexts and <see cref="DomainEvents"/>).
    /// </summary>
    /// <returns>The events, oldest first.</returns>
    public List<IDomainEvent> TakeRaised() => [.. provider.GetServices<IDomainEventSource>().SelectMany(static s => s.TakeDomainEvents())];

    /// <summary>
    /// Delivers events.
    /// </summary>
    /// <param name="events">The events, oldest first.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when every handler ran.</returns>
    public async Task PublishAsync(IReadOnlyList<IDomainEvent> events, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(events);
        foreach (var domainEvent in events)
        {
            var deliver = Deliveries.GetOrAdd(
                domainEvent.GetType(),
                static type => DeliverMethod.MakeGenericMethod(type).CreateDelegate<Func<DomainEventDispatcher, IDomainEvent, CancellationToken, Task>>());
            await deliver(this, domainEvent, cancellationToken);
        }
    }

    /// <summary>
    /// Logs a failed handler.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="eventName">The event type.</param>
    /// <param name="handler">The handler type.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Handler {Handler} of the domain event {EventName} failed")]
    private static partial void LogHandlerFailed(ILogger logger, string eventName, string handler, Exception exception);

    /// <summary>
    /// Logs a handler that took an event.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="eventName">The event type.</param>
    /// <param name="handler">The handler type.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "Handler {Handler} took the domain event {EventName}")]
    private static partial void LogHandlerRan(ILogger logger, string eventName, string handler);

    /// <summary>
    /// Delivers an event to every handler of its type.
    /// </summary>
    /// <typeparam name="TEvent">The event type.</typeparam>
    /// <param name="domainEvent">The event.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when every handler ran.</returns>
    private async Task DeliverAsync<TEvent>(IDomainEvent domainEvent, CancellationToken cancellationToken)
        where TEvent : IDomainEvent
    {
        foreach (var handler in provider.GetServices<IDomainEventHandler<TEvent>>())
        {
            try
            {
                await handler.HandleAsync((TEvent)domainEvent, cancellationToken);
                LogHandlerRan(logger, typeof(TEvent).Name, handler.GetType().Name);
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                LogHandlerFailed(logger, typeof(TEvent).Name, handler.GetType().Name, exception);
            }
        }
    }
}
