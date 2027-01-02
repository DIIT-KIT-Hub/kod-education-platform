namespace ODC.Modules.Documents.Documents.Import.Domain;

/// <summary>
/// The check of an imported file by the trusted lists of the EU.
/// </summary>
/// <param name="Signatures">The signatures checked so, by their place in the file, each with the tool's conclusion, or
/// <see langword="null"/> when there is none.</param>
internal sealed record EuropeanCheck(IReadOnlyDictionary<int, EuropeanFindings?> Signatures)
{
    /// <summary>
    /// Gets a value indicating whether the check was made for one of them at least.
    /// </summary>
    public bool IsMade => Signatures.Values.Any(static f => f is not null);
}
