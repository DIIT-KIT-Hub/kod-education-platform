using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// A round of acquaintance was closed: nobody is asked by it any more.
/// </summary>
/// <param name="RoundId">The round.</param>
[IntegrationEvent("documents.acquaintance-closed")]
public sealed record AcquaintanceClosed(Guid RoundId) : IIntegrationEvent;
