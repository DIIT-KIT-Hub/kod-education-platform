using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// A stamp of an evidence record whose signature and imprint were verified.
/// </summary>
/// <param name="Token">The token.</param>
/// <param name="Stamp">What it certifies and who signed it.</param>
/// <param name="Digest">The digest of its chain.</param>
/// <param name="IsNewTree">Whether it begins a chain, so it covers the files themselves.</param>
internal sealed record EvidenceStampFound(byte[] Token, TimeStamp Stamp, EvidenceDigest Digest, bool IsNewTree);
