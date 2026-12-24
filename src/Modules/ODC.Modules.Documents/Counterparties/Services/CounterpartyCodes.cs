using ODC.Modules.Documents.Counterparties.Domain;

namespace ODC.Modules.Documents.Counterparties.Services;

/// <summary>
/// What of a counterparty's code a reader is shown.
/// </summary>
internal static class CounterpartyCodes
{
    /// <summary>
    /// How many digits of a taxpayer number everybody sees.
    /// </summary>
    private const int ShownDigits = 4;

    /// <summary>
    /// The code of a legal entity is public; a taxpayer number is personal data and keeps only its last digits for whoever
    /// does not keep the directory.
    /// </summary>
    /// <param name="kind">Who the counterparty is.</param>
    /// <param name="code">The code.</param>
    /// <param name="whole">Whether the reader keeps the directory.</param>
    /// <returns>The code to show.</returns>
    public static string? Show(CounterpartyKind kind, string? code, bool whole)
        => code is null || whole || kind == CounterpartyKind.LegalEntity
            ? code
            : code[^ShownDigits..].PadLeft(code.Length, '*');
}
