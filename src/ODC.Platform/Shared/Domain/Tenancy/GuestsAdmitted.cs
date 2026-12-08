using ODC.SharedKernel.Events;

namespace ODC.Platform.Shared.Domain.Tenancy;

/// <summary>
/// People of other organizations were admitted to the organization of the request (a signer of its document, a member of
/// its chat): once the change that admits them is saved, their participation is recorded in the master database. It
/// goes before the other events of the change, so the notifications of the same change reach them as guests.
/// </summary>
/// <param name="OrganizationId">The organization.</param>
/// <param name="UserIds">The people.</param>
[IntegrationEvent("organizations.guests-admitted", First = true)]
public sealed record GuestsAdmitted(Guid OrganizationId, IReadOnlyList<Guid> UserIds) : IIntegrationEvent;
