using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// The certificate a signature was made with, as the document card shows it.
/// </summary>
/// <param name="SubjectFullName">The signer's full name.</param>
/// <param name="SubjectOrganization">The signer's organization, if the certificate names one.</param>
/// <param name="SubjectTaxId">The signer's tax number, if the certificate carries it.</param>
/// <param name="IssuerName">The certification authority.</param>
/// <param name="SerialNumber">The certificate's serial number.</param>
/// <param name="ValidFrom">The start of its validity.</param>
/// <param name="ValidTo">The end of its validity.</param>
public sealed record SignerCertificateDto(
    string SubjectFullName,
    string? SubjectOrganization,
    string? SubjectTaxId,
    string IssuerName,
    string SerialNumber,
    DateTimeOffset? ValidFrom,
    DateTimeOffset? ValidTo)
{
    /// <summary>
    /// Describes a certificate kept with a signature.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The description.</returns>
    public static SignerCertificateDto From(SignerCertificate certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        return new(
            certificate.SubjectFullName,
            certificate.SubjectOrganization,
            certificate.SubjectTaxId,
            certificate.IssuerName,
            certificate.SerialNumber,
            certificate.ValidFrom,
            certificate.ValidTo);
    }
}
