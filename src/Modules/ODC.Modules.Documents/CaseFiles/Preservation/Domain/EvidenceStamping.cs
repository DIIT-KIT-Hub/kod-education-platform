namespace ODC.Modules.Documents.CaseFiles.Preservation.Domain;

/// <summary>
/// An evidence record with a new time-stamp.
/// </summary>
/// <param name="Record">The record (RFC 4998, DER).</param>
/// <param name="Digest">The digest of its newest chain.</param>
/// <param name="At">The time the new stamp certifies.</param>
/// <param name="Authority">The name of the authority.</param>
/// <param name="AuthorityValidUntil">The end of the authority's certificate.</param>
/// <param name="RenewAt">When the record is to be renewed.</param>
public sealed record EvidenceStamping(byte[] Record, EvidenceDigest Digest, DateTimeOffset At, string Authority, DateTimeOffset AuthorityValidUntil, DateTimeOffset RenewAt);
