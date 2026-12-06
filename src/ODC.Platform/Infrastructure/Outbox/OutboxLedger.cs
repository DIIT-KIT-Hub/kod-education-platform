using Microsoft.EntityFrameworkCore;
using ODC.SharedKernel.Events;

namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// The outbox messages the request wrote (scoped), so that it delivers them itself once it succeeded.
/// </summary>
public sealed class OutboxLedger
{
    /// <summary>
    /// The written messages with their database and event.
    /// </summary>
    private readonly List<(DbContext Database, OutboxMessage Message, IIntegrationEvent Event)> _written = [];

    /// <summary>
    /// Remembers a written message.
    /// </summary>
    /// <param name="database">The context that saves it.</param>
    /// <param name="message">The message.</param>
    /// <param name="integrationEvent">Its event.</param>
    public void Add(DbContext database, OutboxMessage message, IIntegrationEvent integrationEvent) => _written.Add((database, message, integrationEvent));

    /// <summary>
    /// Takes the remembered messages.
    /// </summary>
    /// <returns>The messages.</returns>
    public IReadOnlyList<(DbContext Database, OutboxMessage Message, IIntegrationEvent Event)> Take()
    {
        var written = _written.ToList();
        _written.Clear();
        return written;
    }
}
