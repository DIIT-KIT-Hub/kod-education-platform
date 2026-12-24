using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// Somebody did what others were asked as well: the first member of a group, a substitute, or the person a substitute
/// stood in for.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="ActorId">Who acted.</param>
/// <param name="UserIds">The others the document no longer waits for.</param>
[IntegrationEvent("documents.task-taken")]
public sealed record DocumentTaskTaken(Guid DocumentId, Guid ActorId, IReadOnlyList<Guid> UserIds) : IIntegrationEvent;
