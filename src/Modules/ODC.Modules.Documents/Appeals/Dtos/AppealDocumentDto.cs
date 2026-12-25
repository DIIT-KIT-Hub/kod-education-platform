using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// A document of an appeal.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="Number">Its registration number, once it has one.</param>
/// <param name="Title">Its title, when the user sees the document.</param>
/// <param name="Status">Its state.</param>
/// <param name="CompletedAt">When its route was completed.</param>
/// <param name="CanOpen">Whether the user sees the document.</param>
public sealed record AppealDocumentDto(Guid Id, string? Number, string? Title, DocumentStatus Status, DateTimeOffset? CompletedAt, bool CanOpen);
