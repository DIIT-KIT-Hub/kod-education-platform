using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// A document was added to a deal room. It carries identifiers only.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="DocumentId">The document.</param>
/// <param name="ActorId">Who added it.</param>
[IntegrationEvent("documents.deal-room-document-added")]
public sealed record DealRoomDocumentAdded(Guid RoomId, Guid DocumentId, Guid ActorId) : IIntegrationEvent;
