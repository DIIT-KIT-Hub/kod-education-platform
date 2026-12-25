namespace ODC.Modules.Documents.Letterheads.Domain;

/// <summary>
/// What a letterhead prints, as whoever keeps it typed it.
/// </summary>
/// <param name="Kind">What it is for.</param>
/// <param name="Layout">Where the names stand.</param>
/// <param name="HigherBody">The higher body.</param>
/// <param name="FullName">The full name of the organization (blank: the name in the structure).</param>
/// <param name="ShortName">The short name.</param>
/// <param name="UsesDocumentUnit">Whether the unit of the document is printed.</param>
/// <param name="Unit">A fixed structural unit, printed when the document's is not.</param>
/// <param name="KindName">The name of the kind of document, for a letterhead of one kind.</param>
/// <param name="Address">The postal address, for a letter.</param>
/// <param name="Phone">The phone, for a letter.</param>
/// <param name="Email">The e-mail address, for a letter.</param>
/// <param name="Website">The web site, for a letter.</param>
public sealed record LetterheadContent(
    LetterheadKind Kind,
    LetterheadLayout Layout,
    string? HigherBody = null,
    string? FullName = null,
    string? ShortName = null,
    bool UsesDocumentUnit = false,
    string? Unit = null,
    string? KindName = null,
    string? Address = null,
    string? Phone = null,
    string? Email = null,
    string? Website = null);
