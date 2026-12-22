using System.Collections.Frozen;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Messaging;
using ODC.Platform.Modules;
using ODC.SharedKernel.Events;

namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// The integration events of the application by their stable names, and their JSON in the outbox.
/// </summary>
public static class IntegrationEvents
{
    /// <summary>
    /// The JSON of the payloads (web defaults, enums as names).
    /// </summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>
    /// The event types by name.
    /// </summary>
    private static readonly FrozenDictionary<string, Type> Types = ModuleCatalog.WithContracts.SelectMany(static a => a.GetTypes())
        .Where(static t => t is { IsClass: true, IsAbstract: false } && typeof(IIntegrationEvent).IsAssignableFrom(t))
        .ToFrozenDictionary(NameOf, StringComparer.Ordinal);

    /// <summary>
    /// Gets the event types by name.
    /// </summary>
    public static IReadOnlyDictionary<string, Type> All => Types;

    /// <summary>
    /// Gives the stable name of an event type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The name.</returns>
    public static string NameOf(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type.GetCustomAttribute<IntegrationEventAttribute>()?.Name
            ?? throw new InvalidOperationException($"{type.FullName} is an integration event without [IntegrationEvent(\"name\")].");
    }

    /// <summary>
    /// Writes an event into a new outbox message.
    /// </summary>
    /// <param name="integrationEvent">The event.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="batch">The messages written with it (the writing scope's <see cref="OutboxLedger.Batch"/>), or
    /// <see langword="null"/> for a batch of its own.</param>
    /// <returns>The message (going first in its batch when its event is marked so).</returns>
    public static OutboxMessage ToMessage(IIntegrationEvent integrationEvent, DateTimeOffset now, Guid? batch = null)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var type = integrationEvent.GetType();
        return new OutboxMessage(NameOf(type), JsonSerializer.Serialize(integrationEvent, type, Json), now, batch, IntegrationEventOrder.IsFirst(type), OdcTelemetry.CurrentTraceParent());
    }

    /// <summary>
    /// Reads the event of a message.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <returns>The event, or <see langword="null"/> for a name this version does not know.</returns>
    public static IIntegrationEvent? Read(OutboxMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return Types.TryGetValue(message.Type, out var type) ? (IIntegrationEvent?)JsonSerializer.Deserialize(message.Payload, type, Json) : null;
    }
}
