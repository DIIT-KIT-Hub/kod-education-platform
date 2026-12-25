using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// It is time to remind of the last day of a resolution (once a day at most). Whoever reported before the event is
/// delivered is reminded of nothing: the reaction asks whom it still waits for.
/// </summary>
/// <param name="ResolutionId">The resolution.</param>
/// <param name="Soon">The people whose last day comes soon or is today.</param>
/// <param name="Overdue">The people whose last day has passed.</param>
[IntegrationEvent("documents.resolution-due")]
public sealed record ResolutionDue(Guid ResolutionId, IReadOnlyList<Guid> Soon, IReadOnlyList<Guid> Overdue) : IIntegrationEvent;
