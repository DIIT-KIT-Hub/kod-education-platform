using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Letterheads.Domain;

/// <summary>
/// What a type of documents prints on its letterhead besides the letterhead itself. It is replaced whole.
/// </summary>
/// <param name="KindName">The name of the kind on a general letterhead (none: nothing is printed).</param>
/// <param name="Place">Where the documents are made; a letter has no such line.</param>
/// <param name="HasRegistration">Whether the date and the registration index are printed, or blanks for them.</param>
/// <param name="HasHeading">Whether the title is printed as the heading of the text.</param>
/// <param name="HasAddressee">Whether the addressee is printed.</param>
/// <param name="HasReference">Whether a letter names the document it answers.</param>
/// <param name="HasSignature">Whether the positions and names of the signers are printed under the text.</param>
/// <param name="HasExecutor">Whether a letter names who prepared it.</param>
public sealed record LetterheadRequisites(
    string? KindName,
    string? Place,
    bool HasRegistration,
    bool HasHeading,
    bool HasAddressee,
    bool HasReference,
    bool HasSignature,
    bool HasExecutor)
{
    /// <summary>
    /// Maximum length of <see cref="Place"/>.
    /// </summary>
    public const int PlaceMaxLength = 100;

    /// <summary>
    /// The same with its texts checked.
    /// </summary>
    /// <returns>The requisites to keep.</returns>
    /// <exception cref="DomainException">A text is too long.</exception>
    public LetterheadRequisites Checked() => this with
    {
        KindName = Guard.OptionalText(KindName, Letterhead.KindNameMaxLength, "Назва виду на бланку"),
        Place = Guard.OptionalText(Place, PlaceMaxLength, "Місце складання"),
    };
}
