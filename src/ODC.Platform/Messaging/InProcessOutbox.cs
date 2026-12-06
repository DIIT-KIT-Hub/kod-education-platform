using ODC.SharedKernel.Events;

namespace ODC.Platform.Messaging;

/// <summary>
/// Delivers integration events in-process like the other domain events, without storing them (a container without the
/// application's databases: the slice tests).
/// </summary>
/// <param name="dispatcher">Runs the handlers.</param>
internal sealed class InProcessOutbox(DomainEventDispatcher dispatcher) : IIntegrationEventOutbox
{
    /// <summary>
    /// The events waiting for delivery.
    /// </summary>
    private readonly List<IDomainEvent> _pending = [];

    /// <inheritdoc />
    public Task WriteAsync(IReadOnlyList<IIntegrationEvent> events, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(events);
        _pending.AddRange(events);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<bool> DeliverAsync(CancellationToken cancellationToken)
    {
        if (_pending.Count == 0)
        {
            return false;
        }

        var events = _pending.ToList();
        _pending.Clear();
        await dispatcher.PublishAsync(events, cancellationToken);
        return true;
    }
}
