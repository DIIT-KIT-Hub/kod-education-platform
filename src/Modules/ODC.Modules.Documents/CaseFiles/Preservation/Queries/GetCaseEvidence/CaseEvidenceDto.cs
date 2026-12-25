using ODC.Modules.Documents.CaseFiles.Preservation.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Queries.GetCaseEvidence;

/// <summary>
/// The evidence record of a case.
/// </summary>
/// <param name="IsEnabled">Whether the cabinet stamps cases and renews their records.</param>
/// <param name="State">Where the record stands.</param>
/// <param name="FirstStampedAt">The time of the first stamp.</param>
/// <param name="LastStampedAt">The time of the newest stamp.</param>
/// <param name="Authority">Who issued the newest stamp.</param>
/// <param name="AuthorityValidUntil">The end of the certificate of that authority.</param>
/// <param name="RenewalCount">How many times the record was renewed.</param>
/// <param name="RenewAt">When it is to be renewed.</param>
/// <param name="FileCount">How many files it covers.</param>
/// <param name="Digest">The digest of its newest hash tree.</param>
/// <param name="Failure">Why the last attempt failed, if it did.</param>
/// <param name="FailedAt">When that attempt was.</param>
/// <param name="NextAttemptAt">When the next one is made.</param>
public sealed record CaseEvidenceDto(
    bool IsEnabled,
    CaseEvidenceState State,
    DateTimeOffset? FirstStampedAt,
    DateTimeOffset? LastStampedAt,
    string? Authority,
    DateTimeOffset? AuthorityValidUntil,
    int RenewalCount,
    DateTimeOffset? RenewAt,
    int FileCount,
    EvidenceDigest? Digest,
    EvidenceFailure? Failure,
    DateTimeOffset? FailedAt,
    DateTimeOffset? NextAttemptAt);
