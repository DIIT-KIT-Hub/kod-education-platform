using ODC.Modules.Documents.Contracts.Dtos;
using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// A document moved on along its route: it was sent, signed, approved or acknowledged by someone (maybe the last one),
/// declined, or withdrawn by the author. The state tells what happened (in signing: whom it waits for; signed; approved;
/// rejected; a draft again).
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="ActorId">Who moved it on (the author who sent or withdrew it, the participant who acted).</param>
/// <param name="Step">What they did; <see langword="null"/> in a message written before the step was recorded.</param>
[IntegrationEvent("documents.signing-progressed")]
public sealed record DocumentSigningProgressed(Guid DocumentId, Guid ActorId, DocumentProgressStep? Step = null) : IIntegrationEvent;
