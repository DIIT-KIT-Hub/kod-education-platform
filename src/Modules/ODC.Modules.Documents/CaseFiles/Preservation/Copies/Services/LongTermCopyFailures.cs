using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// The refusals of the time-stamping authority as the copies record them.
/// </summary>
internal static class LongTermCopyFailures
{
    /// <summary>
    /// Translates a refusal.
    /// </summary>
    /// <param name="failure">The refusal.</param>
    /// <returns>The reason.</returns>
    public static LongTermCopyFailure Of(EvidenceFailure? failure) => failure switch
    {
        EvidenceFailure.AuthorityUnavailable => LongTermCopyFailure.AuthorityUnavailable,
        EvidenceFailure.AuthorityNotAllowed => LongTermCopyFailure.AuthorityNotAllowed,
        EvidenceFailure.AuthorityRefused => LongTermCopyFailure.AuthorityRefused,
        EvidenceFailure.AuthorityUntrusted => LongTermCopyFailure.AuthorityUntrusted,
        EvidenceFailure.StatusUnknown => LongTermCopyFailure.StatusUnknown,
        _ => LongTermCopyFailure.StampInvalid,
    };
}
