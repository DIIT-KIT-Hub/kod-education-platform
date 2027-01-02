using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// People were let into a deal room. It carries identifiers only.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="ActorId">Who let them in.</param>
/// <param name="People">The people.</param>
[IntegrationEvent("documents.deal-room-member-added")]
public sealed record DealRoomMemberAdded(Guid RoomId, Guid ActorId, IReadOnlyList<Guid> People) : IIntegrationEvent;
