using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// A member of a deal room offered a file. It carries identifiers only.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="OfferId">The offer.</param>
/// <param name="ActorId">Who offered it.</param>
[IntegrationEvent("documents.deal-room-offer-made")]
public sealed record DealRoomOfferMade(Guid RoomId, Guid OfferId, Guid ActorId) : IIntegrationEvent;
