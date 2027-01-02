namespace ODC.Modules.Documents.Documents.External.Options;

/// <summary>
/// Signers without an account whose certificate was issued in the EU (<c>Documents:External:European</c>, ADR 0015): they sign
/// in a program of their own, and the trust in their certificate comes from the European validation service.
/// </summary>
public sealed class EuropeanSignersOptions
{
    /// <summary>
    /// Gets or sets a value indicating whether an author may put such a person on a route. Off by default; it needs
    /// <c>Documents:External:Enabled</c> and the validation service (<c>Validation:Url</c>).
    /// </summary>
    public bool Enabled { get; set; }
}
