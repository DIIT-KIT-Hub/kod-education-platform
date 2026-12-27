using ODC.Modules.Documents.CaseFiles.Preservation.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;

/// <summary>
/// The time-stamp a new version of a copy got.
/// </summary>
/// <param name="At">The time it certifies.</param>
/// <param name="Authority">The name of the authority.</param>
/// <param name="AuthoritySerial">The serial number of the authority's certificate.</param>
/// <param name="AuthorityValidUntil">The end of that certificate.</param>
/// <param name="Digest">The digest it stamps.</param>
/// <param name="StampCount">How many archive time-stamps the version holds.</param>
/// <param name="RenewAt">When the copy is to be renewed.</param>
/// <param name="PendingValidationData">What verifies this stamp, put into the file at the next renewal.</param>
public sealed record LongTermStamping(
    DateTimeOffset At,
    string Authority,
    string AuthoritySerial,
    DateTimeOffset AuthorityValidUntil,
    EvidenceDigest Digest,
    int StampCount,
    DateTimeOffset RenewAt,
    byte[]? PendingValidationData);
