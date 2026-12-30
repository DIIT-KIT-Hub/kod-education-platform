using ODC.Modules.Documents.Letterheads.Domain;

namespace ODC.Modules.Documents.Letterheads.Queries.ListLetterheads;

/// <summary>
/// A letterhead as whoever keeps the types sees it.
/// </summary>
/// <param name="Id">The letterhead.</param>
/// <param name="Name">The name it is chosen by.</param>
/// <param name="Kind">What it is for.</param>
/// <param name="Layout">Where the names stand.</param>
/// <param name="IsActive">Whether a type may choose it.</param>
/// <param name="HigherBody">The higher body.</param>
/// <param name="FullName">The full name of the organization, or none for the name in the structure.</param>
/// <param name="ShortName">The short name.</param>
/// <param name="UsesDocumentUnit">Whether the unit of the document is printed.</param>
/// <param name="Unit">A fixed structural unit.</param>
/// <param name="KindName">The name of the kind of document.</param>
/// <param name="Address">The postal address.</param>
/// <param name="Phone">The phone.</param>
/// <param name="Email">The e-mail address.</param>
/// <param name="Website">The web site.</param>
/// <param name="TypeNames">The types that print on it.</param>
/// <param name="Revision">The revision a change of the letterhead names.</param>
public sealed record LetterheadDto(
    Guid Id,
    string Name,
    LetterheadKind Kind,
    LetterheadLayout Layout,
    bool IsActive,
    string? HigherBody,
    string? FullName,
    string? ShortName,
    bool UsesDocumentUnit,
    string? Unit,
    string? KindName,
    string? Address,
    string? Phone,
    string? Email,
    string? Website,
    IReadOnlyList<string> TypeNames,
    string Revision);
