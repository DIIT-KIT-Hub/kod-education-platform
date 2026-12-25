using ODC.Modules.Documents.Documents.Import.Domain;

namespace ODC.Modules.Documents.Documents.Verification.Queries.VerifyDocument;

/// <summary>
/// A signature made outside the cabinet as the public page shows it: nothing beyond what the page tells of a signature made
/// here, and the verdict.
/// </summary>
/// <param name="SignerName">Whom the certificate names.</param>
/// <param name="SignedAt">The time of signing, if the file tells one.</param>
/// <param name="TimeSource">What tells that time.</param>
/// <param name="CertificateIssuer">The certification authority.</param>
/// <param name="CertificateSerialNumber">The certificate's serial number.</param>
/// <param name="Level">The level of the signature, if it could be told.</param>
/// <param name="Verdict">The verdict of the last check.</param>
/// <param name="Reason">Why it is not simply valid.</param>
public sealed record PublicImportedSignatureDto(
    string SignerName,
    DateTimeOffset? SignedAt,
    ImportTimeSource TimeSource,
    string CertificateIssuer,
    string CertificateSerialNumber,
    string? Level,
    ImportVerdict Verdict,
    ImportReason Reason);
