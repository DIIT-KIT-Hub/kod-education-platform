using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// The last person of a round acknowledged the document.
/// </summary>
/// <param name="RoundId">The round.</param>
[IntegrationEvent("documents.acquaintance-completed")]
public sealed record AcquaintanceCompleted(Guid RoundId) : IIntegrationEvent;
