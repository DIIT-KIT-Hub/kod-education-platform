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
/// <param name="CertificateSha256">
/// The SHA-256 of the signer's certificate as the tool took it (lower-case hexadecimal), or <see langword="null"/> when it found
/// none: whoever relies on the conclusion compares it with the certificate read from the signature itself.
/// </param>
/// <param name="Timestamps">What the tool concluded about the time-stamps that belong to the signature.</param>
public sealed record EuropeanFinding(
    string SignatureSha256,
    string Indication,
    string? SubIndication = null,
    string? Qualification = null,
    DateTimeOffset? SigningTime = null,
    EuropeanTimeSource TimeSource = EuropeanTimeSource.None,
    string? Level = null,
    string? CertificateSha256 = null,
    IReadOnlyList<EuropeanTimeStamp>? Timestamps = null)
{
    /// <summary>
    /// The longest of these texts that is taken.
    /// </summary>
    public const int TextMaxLength = 64;

    /// <summary>
    /// The main indication of a signature the tool found valid.
    /// </summary>
    public const string TotalPassed = "TOTAL_PASSED";

    /// <summary>
    /// The indication of a time-stamp the tool found valid.
    /// </summary>
    public const string Passed = "PASSED";

    /// <summary>
    /// What the tool calls a qualified electronic signature.
    /// </summary>
    public const string QualifiedSignature = "QESig";

    /// <summary>
    /// What the tool calls a time-stamp of a qualified service.
    /// </summary>
    public const string QualifiedTimeStamp = "QTSA";
}
