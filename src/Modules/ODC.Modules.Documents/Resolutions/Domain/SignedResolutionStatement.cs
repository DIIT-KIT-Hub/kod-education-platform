namespace ODC.Modules.Documents.Resolutions.Domain;

/// <summary>
/// The evidence of an author's signature the server verified.
/// </summary>
/// <param name="Statement">The statement they signed (UTF-8).</param>
/// <param name="Signature">The signature file: an enveloped CAdES of the statement.</param>
/// <param name="CertificateIssuer">Who issued the certificate it was verified with.</param>
/// <param name="CertificateSerialNumber">The serial number of that certificate.</param>
public sealed record SignedResolutionStatement(byte[] Statement, byte[] Signature, string CertificateIssuer, string CertificateSerialNumber);
