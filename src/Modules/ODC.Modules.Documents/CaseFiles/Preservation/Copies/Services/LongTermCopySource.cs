using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// What a builder makes the next version of.
/// </summary>
/// <param name="Content">The current version of the file.</param>
/// <param name="Document">The signed document of a detached signature, or <see langword="null"/>.</param>
/// <param name="Evidence">The validation data to add; what the file already holds is not added twice.</param>
/// <param name="Digest">The digest of the time-stamp.</param>
/// <param name="StampAsync">Asks the authority for a token over a digest and verifies it.</param>
internal sealed record LongTermCopySource(
    byte[] Content,
    byte[]? Document,
    CertificateEvidence Evidence,
    EvidenceDigest Digest,
    Func<byte[], CancellationToken, Task<TimeStampAnswer>> StampAsync);
