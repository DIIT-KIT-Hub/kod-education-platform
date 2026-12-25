using System.Globalization;
using ODC.Modules.Documents.Letterheads.Domain;

namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// What a letterhead prints around the text of one document. An empty text prints nothing.
/// </summary>
/// <param name="Layout">Where the names stand.</param>
/// <param name="IsLetter">Whether it is the letterhead of a letter.</param>
/// <param name="HigherBody">The higher body.</param>
/// <param name="Organization">The full name of the organization.</param>
/// <param name="ShortName">Its short name.</param>
/// <param name="Unit">The structural unit.</param>
/// <param name="Details">The reference data of a letter, a line each.</param>
/// <param name="Kind">The name of the kind of document.</param>
/// <param name="Place">Where the document is made.</param>
/// <param name="HasRegistration">Whether the date and the registration index are printed, or blanks for them.</param>
/// <param name="HasHeading">Whether the title is printed as the heading of the text.</param>
/// <param name="Addressees">Whom the document is addressed to.</param>
/// <param name="Reference">The document a letter answers (none: the line is not printed).</param>
/// <param name="Signers">Whose signatures are named.</param>
/// <param name="Executor">Who prepared the letter.</param>
internal sealed record LetterheadText(
    LetterheadLayout Layout,
    bool IsLetter,
    string HigherBody,
    string Organization,
    string ShortName,
    string Unit,
    string Details,
    string Kind,
    string Place,
    bool HasRegistration,
    bool HasHeading,
    IReadOnlyList<string> Addressees,
    LetterheadReference? Reference,
    IReadOnlyList<LetterheadSigner> Signers,
    string Executor)
{
    /// <summary>
    /// Everything it prints as a list of texts for the digest; each list inside is preceded by its length.
    /// </summary>
    /// <returns>The texts.</returns>
    public List<string> Parts()
    {
        List<string> parts =
        [
            Layout.ToString(),
            Flag(IsLetter),
            HigherBody,
            Organization,
            ShortName,
            Unit,
            Details,
            Kind,
            Place,
            Flag(HasRegistration),
            Flag(HasHeading),
            Executor,
            Flag(Reference is not null),
            Reference?.Number ?? string.Empty,
            Reference?.Day ?? string.Empty,
            Addressees.Count.ToString(CultureInfo.InvariantCulture),
        ];
        parts.AddRange(Addressees);
        parts.Add(Signers.Count.ToString(CultureInfo.InvariantCulture));
        foreach (var signer in Signers)
        {
            parts.Add(signer.Position);
            parts.Add(signer.Name);
        }

        return parts;
    }

    /// <summary>
    /// Writes a switch for the digest.
    /// </summary>
    /// <param name="value">The switch.</param>
    /// <returns>One character.</returns>
    private static string Flag(bool value) => value ? "1" : "0";
}
