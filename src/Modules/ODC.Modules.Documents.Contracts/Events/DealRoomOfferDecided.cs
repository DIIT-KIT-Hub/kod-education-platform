using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// A lead of a deal room accepted an offered file or declined it. It carries identifiers only.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="OfferId">The offer.</param>
/// <param name="SubmitterId">Who offered the file.</param>
/// <param name="IsAccepted">Whether a document was made of it.</param>
/// <param name="ActorId">Who decided.</param>
[IntegrationEvent("documents.deal-room-offer-decided")]
public sealed record DealRoomOfferDecided(Guid RoomId, Guid OfferId, Guid SubmitterId, bool IsAccepted, Guid ActorId) : IIntegrationEvent;
