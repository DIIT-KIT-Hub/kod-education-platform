using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// The signing of a document moved on: it was sent for signing, signed by someone (maybe the last signer) or declined.
/// The state tells what happened (in signing: whose turn it is; signed; rejected).
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="ActorId">Who moved it on (the author who sent it, the signer who signed or declined).</param>
[IntegrationEvent("documents.signing-progressed")]
public sealed record DocumentSigningProgressed(Guid DocumentId, Guid ActorId) : IIntegrationEvent;
