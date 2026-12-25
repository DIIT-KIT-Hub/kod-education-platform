using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// What came of a request to the time-stamping authority: a verified token, or why there is none.
/// </summary>
/// <param name="Token">The token, byte for byte.</param>
/// <param name="Stamp">What it certifies.</param>
/// <param name="Failure">Why there is no token to keep.</param>
internal sealed record TimeStampAnswer(byte[]? Token, TimeStamp? Stamp, EvidenceFailure? Failure)
{
    /// <summary>
    /// An answer without a token to keep.
    /// </summary>
    /// <param name="failure">The reason.</param>
    /// <returns>The answer.</returns>
    public static TimeStampAnswer Refused(EvidenceFailure failure) => new(null, null, failure);
}
