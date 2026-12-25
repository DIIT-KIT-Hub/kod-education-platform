using ODC.Modules.Documents.CaseFiles.Preservation.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Commands.VerifyCaseEvidence;

/// <summary>
/// A verified time-stamp of an evidence record.
/// </summary>
/// <param name="StampedAt">The time it certifies.</param>
/// <param name="Authority">Who issued it.</param>
/// <param name="AuthorityValidUntil">The end of the certificate of the authority.</param>
/// <param name="Digest">The digest it is made with.</param>
/// <param name="CoversFiles">Whether it covers the files themselves, or only the stamp before it.</param>
public sealed record EvidenceStampDto(DateTimeOffset StampedAt, string Authority, DateTimeOffset AuthorityValidUntil, EvidenceDigest Digest, bool CoversFiles);
