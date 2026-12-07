namespace ODC.SharedKernel.Events;

/// <summary>
/// The stable name of an integration event in the outbox (<c>module.event</c>): the type may move or be renamed, the
/// stored messages keep their name.
/// </summary>
/// <param name="name">The name.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class IntegrationEventAttribute(string name) : Attribute
{
    /// <summary>
    /// Gets the name.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Gets a value indicating whether the event goes before the other events of its change: the reactions to the same
    /// change may need its effect (the people a change admitted are known as guests before they are notified of it).
    /// </summary>
    public bool First { get; init; }
}
