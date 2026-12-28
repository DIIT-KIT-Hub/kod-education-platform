using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Letterheads.Domain;

namespace ODC.Modules.Documents.Letterheads.Dtos;

/// <summary>
/// The letterhead of a type of documents and what the type prints on it, as an administrator sends them: the choice is
/// replaced whole, so every flag is named.
/// </summary>
/// <param name="LetterheadId">The letterhead.</param>
/// <param name="KindName">The name of the kind on a general letterhead.</param>
/// <param name="Place">Where the documents are made; a letter has no such line.</param>
/// <param name="HasRegistration">Whether the date and the registration index are printed, or blanks for them.</param>
/// <param name="HasHeading">Whether the title is printed as the heading of the text.</param>
/// <param name="HasAddressee">Whether the addressee is printed.</param>
/// <param name="HasReference">Whether a letter names the document it answers.</param>
/// <param name="HasSignature">Whether the positions and names of the signers are printed.</param>
/// <param name="HasExecutor">Whether a letter names who prepared it.</param>
public sealed record DocumentTypeLetterheadInputDto(
    Guid LetterheadId,
    [Display(Name = "Назва виду на бланку")][MaxLength(Letterhead.KindNameMaxLength)] string? KindName,
    [Display(Name = "Місце складання")][MaxLength(LetterheadRequisites.PlaceMaxLength)] string? Place,
    [Display(Name = "Дата й індекс на бланку")][Required] bool? HasRegistration,
    [Display(Name = "Заголовок на бланку")][Required] bool? HasHeading,
    [Display(Name = "Адресат на бланку")][Required] bool? HasAddressee,
    [Display(Name = "Посилання на вхідний документ на бланку")][Required] bool? HasReference,
    [Display(Name = "Підпис на бланку")][Required] bool? HasSignature,
    [Display(Name = "Виконавець на бланку")][Required] bool? HasExecutor)
{
    /// <summary>
    /// What the type prints on the letterhead.
    /// </summary>
    /// <returns>The requisites.</returns>
    public LetterheadRequisites ToRequisites() => new(
        KindName,
        Place,
        HasRegistration!.Value,
        HasHeading!.Value,
        HasAddressee!.Value,
        HasReference!.Value,
        HasSignature!.Value,
        HasExecutor!.Value);
}
