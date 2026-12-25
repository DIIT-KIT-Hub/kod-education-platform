using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// A route reached a step addressed to a position or a group nobody can act for: it waits until somebody can.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="Step">What the step is called.</param>
[IntegrationEvent("documents.step-unfilled")]
public sealed record DocumentStepUnfilled(Guid DocumentId, string Step) : IIntegrationEvent;
