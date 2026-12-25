namespace ODC.Modules.Documents.Resolutions.Queries.GetResolutionSignature;

/// <summary>
/// What the author of a resolution signed.
/// </summary>
/// <param name="Id">The signature.</param>
/// <param name="Statement">The statement, a Ukrainian text.</param>
/// <param name="SignedAt">When the signature was received and verified.</param>
/// <param name="CertificateIssuer">Who issued the certificate.</param>
/// <param name="CertificateSerialNumber">The serial number of the certificate.</param>
/// <param name="IsCurrent">Whether it covers the resolution as it is now.</param>
public sealed record ResolutionSignatureDetailsDto(
    Guid Id,
    string Statement,
    DateTimeOffset SignedAt,
    string CertificateIssuer,
    string CertificateSerialNumber,
    bool IsCurrent);
