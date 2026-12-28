using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Letterheads.Domain;

namespace ODC.Modules.Documents.Letterheads.Dtos;

/// <summary>
/// Body of <c>POST /api/v1/letterheads</c>, <c>PUT /api/v1/letterheads/{id}</c> and <c>POST /api/v1/letterheads/preview</c>.
/// </summary>
/// <param name="Name">The name it is chosen by.</param>
/// <param name="Kind">What it is for.</param>
/// <param name="Layout">Where the names stand.</param>
/// <param name="IsActive">Whether a type may choose it (a new one always may).</param>
/// <param name="UsesDocumentUnit">Whether the unit of the document is printed.</param>
/// <param name="HigherBody">The higher body.</param>
/// <param name="FullName">The full name of the organization (blank: the name in the structure).</param>
/// <param name="ShortName">The short name.</param>
/// <param name="Unit">A fixed structural unit.</param>
/// <param name="KindName">The name of the kind of document, for a letterhead of one kind.</param>
/// <param name="Address">The postal address, for a letter.</param>
/// <param name="Phone">The phone, for a letter.</param>
/// <param name="Email">The e-mail address, for a letter.</param>
/// <param name="Website">The web site, for a letter.</param>
public sealed record LetterheadRequestDto(
    [Display(Name = "Назва бланка")][Required][MaxLength(Letterhead.NameMaxLength)] string Name,
    [Display(Name = "Призначення бланка")][Required] LetterheadKind? Kind,
    [Display(Name = "Розміщення реквізитів")][Required] LetterheadLayout? Layout,
    [Display(Name = "Статус")][Required] bool? IsActive,
    [Display(Name = "Підрозділ документа")][Required] bool? UsesDocumentUnit,
    [Display(Name = "Установа вищого рівня")][MaxLength(Letterhead.LongMaxLength)] string? HigherBody = null,
    [Display(Name = "Повна назва організації")][MaxLength(Letterhead.LongMaxLength)] string? FullName = null,
    [Display(Name = "Скорочена назва організації")][MaxLength(Letterhead.ShortMaxLength)] string? ShortName = null,
    [Display(Name = "Структурний підрозділ")][MaxLength(Letterhead.UnitMaxLength)] string? Unit = null,
    [Display(Name = "Назва виду на бланку")][MaxLength(Letterhead.KindNameMaxLength)] string? KindName = null,
    [Display(Name = "Поштова адреса")][MaxLength(Letterhead.LongMaxLength)] string? Address = null,
    [Display(Name = "Телефон")][MaxLength(Letterhead.ShortMaxLength)] string? Phone = null,
    [Display(Name = "Електронна пошта")][MaxLength(Letterhead.ShortMaxLength)] string? Email = null,
    [Display(Name = "Вебсайт")][MaxLength(Letterhead.ShortMaxLength)] string? Website = null)
{
    /// <summary>
    /// What the letterhead prints.
    /// </summary>
    /// <returns>The content.</returns>
    public LetterheadContent ToContent() => new(
        Kind.GetValueOrDefault(),
        Layout.GetValueOrDefault(),
        HigherBody,
        FullName,
        ShortName,
        UsesDocumentUnit!.Value,
        Unit,
        KindName,
        Address,
        Phone,
        Email,
        Website);
}
