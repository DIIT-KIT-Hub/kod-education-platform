using System.Collections.Concurrent;

namespace ODC.Platform.Messaging;

/// <summary>
/// The classes that handle each kind of event, in the order they were registered (singleton, filled by
/// <see cref="MessagingServiceCollectionExtensions"/>). The outbox runs every handler of a message in a scope of its own,
/// so it needs to know the handlers before it creates any of them: a handler that cannot be created fails alone.
/// </summary>
public sealed class EventHandlerCatalog
{
    /// <summary>
    /// The handler classes by the closed <see cref="IDomainEventHandler{TEvent}"/> they implement.
    /// </summary>
    private readonly ConcurrentDictionary<Type, List<Type>> _handlers = new();

    /// <summary>
    /// The handler classes of an event type, in the order of their registration.
    /// </summary>
    /// <param name="eventType">The event type.</param>
    /// <returns>The handler classes (each is registered as itself too, scoped).</returns>
    public IReadOnlyList<Type> HandlersOf(Type eventType)
    {
        ArgumentNullException.ThrowIfNull(eventType);
        return _handlers.TryGetValue(typeof(IDomainEventHandler<>).MakeGenericType(eventType), out var handlers) ? handlers : [];
    }

    /// <summary>
    /// Records a handler class of an event.
    /// </summary>
    /// <param name="contract">The closed <see cref="IDomainEventHandler{TEvent}"/>.</param>
    /// <param name="handler">The class.</param>
    internal void Add(Type contract, Type handler)
    {
        var handlers = _handlers.GetOrAdd(contract, static _ => []);
        if (!handlers.Contains(handler))
        {
            handlers.Add(handler);
        }
    }
}
