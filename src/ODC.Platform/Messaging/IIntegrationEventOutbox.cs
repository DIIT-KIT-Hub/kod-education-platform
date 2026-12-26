using ODC.SharedKernel.Events;

namespace ODC.Platform.Messaging;

/// <summary>
/// Where the request pipeline puts the integration events of a request that succeeded and how it delivers them: the
/// transactional outbox in the application (<c>OutboxDelivery</c>), in-process delivery where no database is set up.
/// </summary>
public interface IIntegrationEventOutbox
{
    /// <summary>
    /// Writes integration events raised after the request's last save. Inside a reaction to another event a failure is
    /// thrown, so that the reaction is run again.
    /// </summary>
    /// <param name="events">The events.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task WriteAsync(IReadOnlyList<IIntegrationEvent> events, CancellationToken cancellationToken);

    /// <summary>
    /// Delivers the integration events the request wrote.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token of the handlers.</param>
    /// <returns><see langword="true"/> when there were any.</returns>
    Task<bool> DeliverAsync(CancellationToken cancellationToken);
}
