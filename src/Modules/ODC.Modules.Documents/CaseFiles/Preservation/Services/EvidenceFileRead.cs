using ODC.Modules.Documents.CaseFiles.Preservation.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// A covered file read again.
/// </summary>
/// <param name="File">The file.</param>
/// <param name="IsMissing">Whether the storage has no such file.</param>
/// <param name="Digests">Its digests, or <see langword="null"/> when it is lost or not the registered one.</param>
internal sealed record EvidenceFileRead(CaseEvidenceFile File, bool IsMissing, IReadOnlyDictionary<EvidenceDigest, byte[]>? Digests);
