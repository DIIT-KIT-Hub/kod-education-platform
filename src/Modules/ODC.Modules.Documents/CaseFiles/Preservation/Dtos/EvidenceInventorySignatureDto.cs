using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Dtos;

/// <summary>
/// What the cabinet established about a signature when it was received.
/// </summary>
/// <param name="Format">The format of the signature.</param>
/// <param name="Level">Its level.</param>
/// <param name="SignedAt">The moment of the signature.</param>
/// <param name="Check">What established that it was valid.</param>
/// <param name="SignedFileSha256">The SHA-256 of the signed file.</param>
/// <param name="CertificateIssuer">Who issued the certificate.</param>
/// <param name="CertificateSerialNumber">The serial number of the certificate.</param>
internal sealed record EvidenceInventorySignatureDto(
    SignatureFormat Format,
    string? Level,
    DateTimeOffset SignedAt,
    SignatureCheck Check,
    string SignedFileSha256,
    string CertificateIssuer,
    string CertificateSerialNumber);
