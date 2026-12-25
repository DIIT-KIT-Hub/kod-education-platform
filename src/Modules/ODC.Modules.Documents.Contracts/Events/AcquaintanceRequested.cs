using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// People were added to a round of acquaintance: they are asked to read a completed document. The event names the round
/// alone, however many people there are; the reaction reads them batch by batch.
/// </summary>
/// <param name="RoundId">The round.</param>
/// <param name="FirstBatch">The first batch of the new people.</param>
/// <param name="LastBatch">The last one.</param>
[IntegrationEvent("documents.acquaintance-requested")]
public sealed record AcquaintanceRequested(Guid RoundId, int FirstBatch, int LastBatch) : IIntegrationEvent;
