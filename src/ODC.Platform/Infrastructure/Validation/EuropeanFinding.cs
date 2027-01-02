namespace ODC.Platform.Infrastructure.Validation;

/// <summary>
/// The conclusion about one signature, in the tool's own terms.
/// </summary>
/// <param name="SignatureSha256">The SHA-256 of the signature's value (lower-case hexadecimal): which signature this is.</param>
/// <param name="Indication">The main indication of ETSI EN 319 102-1 (<c>TOTAL_PASSED</c>, <c>INDETERMINATE</c>, <c>TOTAL_FAILED</c>).</param>
/// <param name="SubIndication">Its sub-indication.</param>
/// <param name="Qualification">What the tool calls the qualification (<c>QESig</c>, <c>AdESig-QC</c>, <c>N/A</c> …).</param>
/// <param name="SigningTime">The signing time it reports.</param>
/// <param name="TimeSource">Where that time is from.</param>
/// <param name="Level">The format with the level (<c>PAdES-BASELINE-LT</c>).</param>
public sealed record EuropeanFinding(
    string SignatureSha256,
    string Indication,
    string? SubIndication = null,
    string? Qualification = null,
    DateTimeOffset? SigningTime = null,
    EuropeanTimeSource TimeSource = EuropeanTimeSource.None,
    string? Level = null)
{
    /// <summary>
    /// The longest of these texts that is taken.
    /// </summary>
    public const int TextMaxLength = 64;
}
