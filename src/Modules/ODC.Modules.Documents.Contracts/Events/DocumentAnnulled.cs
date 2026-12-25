using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// A completed document was annulled by agreement of its parties. The event carries identifiers only.
/// </summary>
/// <param name="DocumentId">The annulled document.</param>
/// <param name="ActId">The act that annuls it.</param>
/// <param name="ActorId">Who signed the act last, or <see langword="null"/> for a person without an account.</param>
[IntegrationEvent("documents.annulled")]
public sealed record DocumentAnnulled(Guid DocumentId, Guid ActId, Guid? ActorId) : IIntegrationEvent;
