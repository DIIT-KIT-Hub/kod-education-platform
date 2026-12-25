using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Dtos;

/// <summary>
/// The signature the author chooses for a route. What the choice leaves out takes the default of a new document
/// (<see cref="SignatureChain.DefaultFormat"/>, <see cref="SignatureChain.DefaultPackaging"/>,
/// <see cref="SignatureChain.DefaultLevelOf"/>) or stays as it is on a corrected one.
/// </summary>
/// <param name="Format">The signature format, or <see langword="null"/>.</param>
/// <param name="Packaging">The packaging (a choice of CAdES only), or <see langword="null"/>.</param>
/// <param name="Level">The signature level (B-B, B-T, B-LT or B-LTA), or <see langword="null"/>.</param>
/// <param name="International">Whether the document goes to recipients in the EU, or <see langword="null"/>.</param>
public sealed record SignatureChoiceDto(SignatureFormat? Format, SignaturePackaging? Packaging, string? Level, bool? International = null)
{
    /// <summary>
    /// Gets a choice that leaves everything to the defaults.
    /// </summary>
    public static SignatureChoiceDto Default { get; } = new(null, null, null);
}
