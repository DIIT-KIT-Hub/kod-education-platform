using System.Collections.Concurrent;
using System.Reflection;
using ODC.SharedKernel.Events;

namespace ODC.Platform.Messaging;

/// <summary>
/// The order in which the integration events of one change are written and delivered: those marked
/// <see cref="IntegrationEventAttribute.First"/> (an admission of guests) before the others, otherwise as raised.
/// </summary>
public static class IntegrationEventOrder
{
    /// <summary>
    /// Whether each event type goes first.
    /// </summary>
    private static readonly ConcurrentDictionary<Type, bool> Firsts = new();

    /// <summary>
    /// Orders the events of a change (a stable order: the rest keep the order they were raised in).
    /// </summary>
    /// <typeparam name="TEvent">The event type.</typeparam>
    /// <param name="events">The events, as raised.</param>
    /// <returns>The events in their order of delivery.</returns>
    public static List<TEvent> Sort<TEvent>(IEnumerable<TEvent> events)
        where TEvent : IDomainEvent
    {
        ArgumentNullException.ThrowIfNull(events);
        return [.. events.OrderBy(static e => IsFirst(e.GetType()) ? 0 : 1)];
    }

    /// <summary>
    /// Whether an event type goes before the other events of its change.
    /// </summary>
    /// <param name="type">The event type.</param>
    /// <returns>True when it goes first.</returns>
    internal static bool IsFirst(Type type) =>
        Firsts.GetOrAdd(type, static t => t.GetCustomAttribute<IntegrationEventAttribute>()?.First == true);
}
