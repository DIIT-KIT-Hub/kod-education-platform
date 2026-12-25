using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Letterheads.Domain;

namespace ODC.Modules.Documents.Letterheads.Dtos;

/// <summary>
/// The letterhead of a type of documents and what the type prints on it.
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
public sealed record DocumentTypeLetterheadDto(
    Guid LetterheadId,
    [Display(Name = "Назва виду на бланку")][MaxLength(Letterhead.KindNameMaxLength)] string? KindName,
    [Display(Name = "Місце складання")][MaxLength(LetterheadRequisites.PlaceMaxLength)] string? Place,
    bool HasRegistration,
    bool HasHeading,
    bool HasAddressee,
    bool HasReference,
    bool HasSignature,
    bool HasExecutor)
{
    /// <summary>
    /// Describes the choice of a type.
    /// </summary>
    /// <param name="letterheadId">The letterhead, if any.</param>
    /// <param name="requisites">What the type prints.</param>
    /// <returns>The choice, or <see langword="null"/> without a letterhead.</returns>
    public static DocumentTypeLetterheadDto? Of(Guid? letterheadId, LetterheadRequisites? requisites)
        => letterheadId is { } id && requisites is not null
            ? new DocumentTypeLetterheadDto(
                id,
                requisites.KindName,
                requisites.Place,
                requisites.HasRegistration,
                requisites.HasHeading,
                requisites.HasAddressee,
                requisites.HasReference,
                requisites.HasSignature,
                requisites.HasExecutor)
            : null;

    /// <summary>
    /// What the type prints on the letterhead.
    /// </summary>
    /// <returns>The requisites.</returns>
    public LetterheadRequisites ToRequisites() => new(KindName, Place, HasRegistration, HasHeading, HasAddressee, HasReference, HasSignature, HasExecutor);
}
