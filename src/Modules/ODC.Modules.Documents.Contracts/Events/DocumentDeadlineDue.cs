using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// It is time to remind of a document's deadline (once a day at most). Whoever acted before the event is delivered is
/// reminded of nothing: the reaction asks whom the document still waits for.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="Soon">The participants whose deadline comes soon or is today.</param>
/// <param name="Overdue">The participants whose deadline has passed.</param>
[IntegrationEvent("documents.deadline-due")]
public sealed record DocumentDeadlineDue(Guid DocumentId, IReadOnlyList<Guid> Soon, IReadOnlyList<Guid> Overdue) : IIntegrationEvent;
