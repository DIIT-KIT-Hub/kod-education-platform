namespace ODC.Modules.Documents.Signing.Queries.ListTaxNumberEvidence;

/// <summary>
/// One confirmation of a taxpayer number by a signature of the cabinet's statement (review R2-V03).
/// </summary>
/// <param name="Id">The evidence (its signature file: <c>GET /api/v1/signing/tax-number-evidence/{userId}/{id}/signature</c>).</param>
/// <param name="ConfirmedAt">When the signature confirmed the number.</param>
/// <param name="CertificateIssuer">The issuer of the certificate the signature was verified with.</param>
/// <param name="CertificateSerialNumber">The serial number of that certificate.</param>
/// <param name="Statement">The statement the owner signed, as the browser showed it (UTF-8 text).</param>
public sealed record TaxNumberEvidenceDto(Guid Id, DateTimeOffset ConfirmedAt, string CertificateIssuer, string CertificateSerialNumber, string Statement);
