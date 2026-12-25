using ODC.Modules.Documents.CaseFiles.Preservation.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// What an attempt to stamp a case prepared to be saved: a stamped record, or why there is none.
/// </summary>
/// <param name="Stamping">The stamped record.</param>
/// <param name="Files">The covered files with their new digests, when the attempt built a hash tree.</param>
/// <param name="Inventory">The list the record covers, of a first record.</param>
/// <param name="Failure">Why there is no record.</param>
/// <param name="IsAuthorityAtFault">Whether the next case would most likely fail the same way, so the round ends.</param>
internal sealed record EvidenceDraft(
    EvidenceStamping? Stamping,
    IReadOnlyList<CaseEvidenceFile> Files,
    byte[]? Inventory,
    EvidenceFailure? Failure,
    bool IsAuthorityAtFault)
{
    /// <summary>
    /// An attempt that failed at the case itself.
    /// </summary>
    /// <param name="failure">The reason.</param>
    /// <returns>The outcome.</returns>
    public static EvidenceDraft Failed(EvidenceFailure failure) => new(null, [], null, failure, IsAuthorityAtFault: false);
}
