using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Contracts.Events;

/// <summary>
/// The terms of a contract were set or changed, or it was closed: what its keepers were reminded of holds no more.
/// </summary>
/// <param name="DocumentId">The contract's document.</param>
[IntegrationEvent("documents.contract-terms-changed")]
public sealed record ContractTermsChanged(Guid DocumentId) : IIntegrationEvent;
