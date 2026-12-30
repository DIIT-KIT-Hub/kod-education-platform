using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Letterheads.Domain;
using ODC.Modules.Documents.Letterheads.Dtos;

namespace ODC.Modules.Documents.Letterheads.Commands.UpdateLetterhead;

/// <summary>
/// Body of <c>PUT /api/v1/letterheads/{id}</c>.
/// </summary>
/// <param name="Name">The name it is chosen by.</param>
/// <param name="Kind">What it is for.</param>
/// <param name="Layout">Where the names stand.</param>
/// <param name="IsActive">Whether a type may choose it.</param>
/// <param name="UsesDocumentUnit">Whether the unit of the document is printed.</param>
/// <param name="Revision">The revision of the letterhead the change was made from.</param>
/// <param name="HigherBody">The higher body.</param>
/// <param name="FullName">The full name of the organization (blank: the name in the structure).</param>
/// <param name="ShortName">The short name.</param>
/// <param name="Unit">A fixed structural unit.</param>
/// <param name="KindName">The name of the kind of document, for a letterhead of one kind.</param>
/// <param name="Address">The postal address, for a letter.</param>
/// <param name="Phone">The phone, for a letter.</param>
/// <param name="Email">The e-mail address, for a letter.</param>
/// <param name="Website">The web site, for a letter.</param>
public sealed record UpdateLetterheadRequestDto(
    string Name,
    LetterheadKind? Kind,
    LetterheadLayout? Layout,
    bool? IsActive,
    bool? UsesDocumentUnit,
    [Display(Name = "Версія запису")][Required] string? Revision,
    string? HigherBody = null,
    string? FullName = null,
    string? ShortName = null,
    string? Unit = null,
    string? KindName = null,
    string? Address = null,
    string? Phone = null,
    string? Email = null,
    string? Website = null)
    : LetterheadRequestDto(Name, Kind, Layout, IsActive, UsesDocumentUnit, HigherBody, FullName, ShortName, Unit, KindName, Address, Phone, Email, Website);
