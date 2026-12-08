using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// Records the participation of people of other organizations once the change that admitted them was saved (a document
/// with them on its route, a chat with them among its members), so a refused change leaves them no access. The write
/// goes through the transactional outbox (<see cref="GuestsAdmitted"/> is an integration event saved with the change), so a
/// crash after the save loses nothing: the outbox delivers it again, and the write bears a second delivery. Only a
/// failure that stays after every retry (a message that went dead, which turns the health check degraded) leaves the
/// participation out until that route or chat is saved again; the lists gathered from every organization then miss it,
/// never show what should not be seen.
/// </summary>
/// <param name="memberships">Records participations.</param>
internal sealed class GuestAdmission(Memberships memberships) : IDomainEventHandler<GuestsAdmitted>
{
    /// <inheritdoc />
    public Task HandleAsync(GuestsAdmitted domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return memberships.ParticipateAsync(domainEvent.OrganizationId, domainEvent.UserIds, admitted: true, cancellationToken);
    }
}
