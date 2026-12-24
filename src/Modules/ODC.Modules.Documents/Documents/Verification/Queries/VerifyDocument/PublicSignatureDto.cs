using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Verification.Queries.VerifyDocument;

/// <summary>
/// A signature as the public page shows it.
/// </summary>
/// <param name="SignerName">The signer's full name.</param>
/// <param name="Role">Their role on the route.</param>
/// <param name="SignedAt">The signing time.</param>
/// <param name="CertificateIssuer">The certification authority.</param>
/// <param name="CertificateSerialNumber">The certificate's serial number.</param>
/// <param name="Level">The level of the signature.</param>
/// <param name="VerifiedByServer">Whether the server verified it when it was received.</param>
public sealed record PublicSignatureDto(
    string SignerName,
    ParticipantRole Role,
    DateTimeOffset SignedAt,
    string CertificateIssuer,
    string CertificateSerialNumber,
    string? Level,
    bool VerifiedByServer);
