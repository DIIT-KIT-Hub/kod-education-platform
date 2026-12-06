using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// Records the participation of people of other organizations once the change that admitted them was saved (a document
/// with them on its route, a chat with them among its members), so a refused change leaves them no access. A crash
/// between the two saves loses the participation: the person is admitted again with the next change of that route or
/// chat, and until then the lists gathered from every organization miss it (nothing is shown that should not be).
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
