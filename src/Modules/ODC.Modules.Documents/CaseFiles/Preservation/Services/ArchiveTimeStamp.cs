using ODC.Modules.Documents.CaseFiles.Preservation.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// An archive time-stamp of an evidence record (RFC 4998 §4).
/// </summary>
/// <param name="Digest">The digest of the hash tree and of the stamp's imprint.</param>
/// <param name="ReducedTree">The reduced hash tree: the first list holds the digests of the covered objects, each further one
/// what is hashed with the result of the list before. Empty when the stamp covers a single digest as it is.</param>
/// <param name="Token">The RFC 3161 token, byte for byte as the authority sent it.</param>
internal sealed record ArchiveTimeStamp(EvidenceDigest Digest, IReadOnlyList<IReadOnlyList<byte[]>> ReducedTree, byte[] Token);
