namespace ODC.Modules.Documents.Documents.Import.Domain;

/// <summary>
/// What the tool that knows the trusted lists of the EU concluded about one signature, in its own terms. It is no verdict of the
/// cabinet and changes none.
/// </summary>
/// <param name="Indication">The main indication (<c>TOTAL_PASSED</c>, <c>INDETERMINATE</c>, <c>TOTAL_FAILED</c>).</param>
/// <param name="SubIndication">Its sub-indication.</param>
/// <param name="Qualification">What the tool calls the qualification.</param>
/// <param name="Level">The format with the level.</param>
/// <param name="SignedAt">The signing time it reports.</param>
/// <param name="TimeSource">What tells that time.</param>
public sealed record EuropeanFindings(
    string Indication,
    string? SubIndication,
    string? Qualification,
    string? Level,
    DateTimeOffset? SignedAt,
    ImportTimeSource TimeSource)
{
    /// <summary>
    /// The longest of the texts.
    /// </summary>
    public const int TextMaxLength = 64;
}
