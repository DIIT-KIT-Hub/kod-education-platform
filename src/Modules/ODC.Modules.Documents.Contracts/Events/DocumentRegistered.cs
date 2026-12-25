using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// A document was registered in a journal and has its index. The event carries identifiers only.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RegistrarId">Who registered it, or <see langword="null"/> when the cabinet did as its route ended.</param>
[IntegrationEvent("documents.registered")]
public sealed record DocumentRegistered(Guid DocumentId, Guid? RegistrarId) : IIntegrationEvent;
