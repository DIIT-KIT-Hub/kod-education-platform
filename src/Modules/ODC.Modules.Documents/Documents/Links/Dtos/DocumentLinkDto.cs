using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Domain;

namespace ODC.Modules.Documents.Documents.Links.Dtos;

/// <summary>
/// A link of a document as its card shows it.
/// </summary>
/// <param name="Id">The link.</param>
/// <param name="Kind">What the document the link was made from is to the other.</param>
/// <param name="IsIncoming">Whether the link was made from the other document, so its kind reads the other way round.</param>
/// <param name="DocumentId">The other document.</param>
/// <param name="RegistrationNumber">Its registration number.</param>
/// <param name="Title">Its title as the current user sees it.</param>
/// <param name="Status">Its state.</param>
public sealed record DocumentLinkDto(
    Guid Id,
    DocumentLinkKind Kind,
    bool IsIncoming,
    Guid DocumentId,
    string? RegistrationNumber,
    string Title,
    DocumentStatus Status);
