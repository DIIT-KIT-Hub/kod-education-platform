using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// It is time to remind of the deadline of a citizen's appeal (once a day at most).
/// </summary>
/// <param name="AppealId">The appeal.</param>
[IntegrationEvent("documents.appeal-due")]
public sealed record AppealDue(Guid AppealId) : IIntegrationEvent;
