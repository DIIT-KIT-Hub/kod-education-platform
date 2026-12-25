namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// The stored evidence of one signature.
/// </summary>
/// <param name="Name">The signer's name.</param>
/// <param name="Format">The format.</param>
/// <param name="Level">The level.</param>
/// <param name="SignedAt">The time of the signature.</param>
/// <param name="TimeSource">Where that time comes from.</param>
/// <param name="Check">What checked the signature.</param>
/// <param name="CertificateIssuer">Who issued the certificate.</param>
/// <param name="CertificateSerialNumber">The certificate's serial number.</param>
/// <param name="SignedFileSha256">The SHA-256 of the file it signs.</param>
/// <param name="AnnulmentReason">Why it no longer counts.</param>
/// <param name="AnnulledAt">Since when it does not.</param>
public sealed record DocumentProtocolSignatureDto(
    string Name,
    string Format,
    string? Level,
    DateTimeOffset SignedAt,
    string TimeSource,
    string Check,
    string CertificateIssuer,
    string CertificateSerialNumber,
    string SignedFileSha256,
    string? AnnulmentReason,
    DateTimeOffset? AnnulledAt);
