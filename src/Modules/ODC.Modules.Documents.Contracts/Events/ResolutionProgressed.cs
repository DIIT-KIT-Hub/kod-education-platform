using ODC.Modules.Documents.Contracts.Dtos;
using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// Something happened to a resolution on a document. It carries identifiers only.
/// </summary>
/// <param name="ResolutionId">The resolution.</param>
/// <param name="ActorId">Who did it.</param>
/// <param name="Step">What.</param>
/// <param name="People">The people it concerns: those assigned, whose report it is about, or everybody a closed one named.</param>
/// <param name="ChangeId">The change of the last day (<see cref="ResolutionStep.DueMoved"/> only).</param>
[IntegrationEvent("documents.resolution-progressed")]
public sealed record ResolutionProgressed(Guid ResolutionId, Guid ActorId, ResolutionStep Step, IReadOnlyList<Guid> People, Guid? ChangeId = null) : IIntegrationEvent;
