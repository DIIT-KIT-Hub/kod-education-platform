using ODC.SharedKernel.Events;

namespace ODC.Platform.Shared.Domain.Users;

/// <summary>
/// A person no longer works in the organization of the request: their last position there is gone (their membership
/// ended). What they took part in as a member (group chats) lets them go.
/// </summary>
/// <param name="UserId">The person.</param>
[IntegrationEvent("people.left-organization")]
public sealed record LeftOrganization(Guid UserId) : IIntegrationEvent;
