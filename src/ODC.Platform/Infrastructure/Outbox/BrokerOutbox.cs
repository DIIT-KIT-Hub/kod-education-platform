using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Events;

namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// The outbox of a process that serves requests while the workers deliver (<see cref="OutboxDeliveryMode.Broker"/>;
/// scoped): the messages are written like always, with the change; once the request succeeded, the broker gets pointers
/// to them and the request goes on. A pointer that does not reach the broker is no failed attempt of anything: the
/// messages are in the database, and the worker's dispatcher delivers them after <see cref="OutboxMessage.Grace"/>. There
/// is deliberately no delivery here instead — a request would then run the workers' reactions exactly when the system is
/// in trouble. What a reaction itself raises is delivered where the reaction runs (<see cref="OutboxDelivery"/>, with its
/// limit of nested reactions).
/// </summary>
/// <param name="inline">Writes the messages, and delivers those of a reaction.</param>
/// <param name="ledger">The messages the request wrote.</param>
/// <param name="organization">The scope's organization.</param>
/// <param name="delivered">Tells whether this scope is a reaction's.</param>
/// <param name="outgoing">Takes the pointers.</param>
internal sealed class BrokerOutbox(
    OutboxDelivery inline,
    OutboxLedger ledger,
    OrganizationContext organization,
    DeliveredMessage delivered,
    BrokerOutgoing outgoing) : IIntegrationEventOutbox
{
    /// <inheritdoc />
    public Task WriteAsync(IReadOnlyList<IIntegrationEvent> events, CancellationToken cancellationToken) => inline.WriteAsync(events, cancellationToken);

    /// <inheritdoc />
    public Task<bool> DeliverAsync(CancellationToken cancellationToken)
    {
        if (delivered.Depth > 0)
        {
            return inline.DeliverAsync(cancellationToken);
        }

        var written = ledger.Take();
        foreach (var (database, message, _) in written)
        {
            // The request's context is done with them, as after a delivery here.
            database.Entry(message).State = EntityState.Detached;
        }

        foreach (var group in written.GroupBy(static w => (Master: w.Database is MasterDbContext, w.Message.Batch)))
        {
            Guid? database = group.Key.Master ? null : organization.Require().Id;
            foreach (var part in group.OrderBy(static w => w.Message.GoesFirst ? 0 : 1).Select(static w => w.Message.Id).Chunk(OutboxPointer.MaxMessages))
            {
                _ = outgoing.Send(new OutboxPointer(database, group.Key.Batch, part));
            }
        }

        // Nothing was delivered here, so nothing new was raised.
        return Task.FromResult(false);
    }
}
