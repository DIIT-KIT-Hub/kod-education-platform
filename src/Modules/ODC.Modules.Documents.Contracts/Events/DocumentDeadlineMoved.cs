using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// The deadline of a document's current stage was moved. The event carries identifiers only; the reason stays with the
/// change.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="ChangeId">The change.</param>
/// <param name="ActorId">Who moved it.</param>
[IntegrationEvent("documents.deadline-moved")]
public sealed record DocumentDeadlineMoved(Guid DocumentId, Guid ChangeId, Guid ActorId) : IIntegrationEvent;
