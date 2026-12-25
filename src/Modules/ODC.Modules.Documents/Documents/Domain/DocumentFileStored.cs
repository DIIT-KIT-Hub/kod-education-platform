using ODC.SharedKernel.Events;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A document got a file: it was registered, or its file was replaced. It stays inside the module (the full-text index reads
/// the file soon instead of at its next round), so it is lost with the process: the round finds the file anyway.
/// </summary>
/// <param name="DocumentId">The document.</param>
public sealed record DocumentFileStored(Guid DocumentId) : IDomainEvent;
