using ODC.Modules.Documents.Documents.Links.Domain;

namespace ODC.Modules.Documents.Documents.Links.Dtos;

/// <summary>
/// A link with a document that was destroyed by an act: only its record is left.
/// </summary>
/// <param name="Id">The link.</param>
/// <param name="Kind">What the document the link was made from is to the other.</param>
/// <param name="IsIncoming">Whether the link was made from the destroyed document, so its kind reads the other way round.</param>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="Title">The title.</param>
/// <param name="ActName">The number of the act of destruction.</param>
/// <param name="DestroyedAt">When it was destroyed.</param>
public sealed record DestroyedLinkDto(
    Guid Id,
    DocumentLinkKind Kind,
    bool IsIncoming,
    string? RegistrationNumber,
    string Title,
    string ActName,
    DateTimeOffset DestroyedAt);
