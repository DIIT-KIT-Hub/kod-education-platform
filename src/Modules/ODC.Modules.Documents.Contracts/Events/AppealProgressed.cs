using ODC.Modules.Documents.Contracts.Dtos;
using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// The work on a citizen's appeal moved on. The reaction reads the appeal as it is (<c>IAppealFacts</c>).
/// </summary>
/// <param name="AppealId">The appeal.</param>
/// <param name="ActorId">Who moved it on, or <see langword="null"/> when its answer was signed.</param>
/// <param name="Step">What happened.</param>
[IntegrationEvent("documents.appeal-progressed")]
public sealed record AppealProgressed(Guid AppealId, Guid? ActorId, AppealStep Step) : IIntegrationEvent;
