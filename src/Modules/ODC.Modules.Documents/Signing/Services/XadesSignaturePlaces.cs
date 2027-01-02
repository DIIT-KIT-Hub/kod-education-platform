namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Where the unsigned properties of one signature stand in a file.
/// </summary>
/// <param name="Qualifying">The <c>xades:QualifyingProperties</c>.</param>
/// <param name="Unsigned">The <c>xades:UnsignedProperties</c>, if any.</param>
/// <param name="Properties">The <c>xades:UnsignedSignatureProperties</c>, if any, with the place of each property.</param>
internal sealed record XadesSignaturePlaces(XadesPlace Qualifying, XadesPlace? Unsigned, XadesPlace? Properties)
{
    /// <summary>
    /// Gets how many of the elements around the properties are missing: none, the inner one, or both.
    /// </summary>
    public int MissingContainers => (Unsigned, Properties) switch
    {
        (null, _) => 2,
        (_, null) => 1,
        _ => 0,
    };

    /// <summary>
    /// Gets where new properties go: after the last one; else, with the elements around them, where the schema has these — the
    /// properties of the signature first among the unsigned ones, the unsigned ones last among the qualifying ones.
    /// </summary>
    public int Insertion => Properties?.ContentEnd ?? Unsigned?.ContentStart ?? Qualifying.ContentEnd;
}
