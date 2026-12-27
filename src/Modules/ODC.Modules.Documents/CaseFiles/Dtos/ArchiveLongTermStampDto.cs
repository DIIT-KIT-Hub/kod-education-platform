using ODC.Modules.Documents.CaseFiles.Preservation.Domain;

namespace ODC.Modules.Documents.CaseFiles.Dtos;

/// <summary>
/// A time-stamp of a long-term copy in the archive package of a case.
/// </summary>
/// <param name="At">The time it certifies.</param>
/// <param name="Authority">The authority.</param>
/// <param name="AuthoritySerial">The serial number of the authority's certificate.</param>
/// <param name="Digest">The digest it stamps.</param>
/// <param name="SourceSha256">The SHA-256 of the file before it.</param>
/// <param name="ResultSha256">The SHA-256 of the file with it.</param>
internal sealed record ArchiveLongTermStampDto(
    DateTimeOffset At,
    string Authority,
    string AuthoritySerial,
    EvidenceDigest Digest,
    string SourceSha256,
    string ResultSha256);
