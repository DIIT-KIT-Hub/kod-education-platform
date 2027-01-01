using ODC.Modules.Identity.Auth.Saml.Domain;

namespace ODC.Modules.Identity.Auth.Saml.Dtos;

/// <summary>
/// A certificate whose key may sign a provider's answers.
/// </summary>
/// <param name="Content">The certificate itself (base64), as a change of the provider names it.</param>
/// <param name="Subject">Whom it was issued to.</param>
/// <param name="Thumbprint">The SHA-256 of the certificate, to compare it with the provider's page.</param>
/// <param name="NotBefore">Since when it is in force.</param>
/// <param name="NotAfter">Until when it is in force; afterwards nothing signed with it is accepted.</param>
public sealed record SamlCertificateDto(string Content, string Subject, string Thumbprint, DateTimeOffset NotBefore, DateTimeOffset NotAfter)
{
    /// <summary>
    /// Describes certificates.
    /// </summary>
    /// <param name="certificates">The certificates as they are kept.</param>
    /// <returns>The certificates in the same order; one that cannot be read is left out.</returns>
    internal static IReadOnlyList<SamlCertificateDto> Of(IEnumerable<string> certificates)
    {
        var described = new List<SamlCertificateDto>();
        foreach (var content in certificates)
        {
            using var certificate = SamlCertificate.Find(content);
            if (certificate is not null)
            {
                described.Add(new SamlCertificateDto(
                    Convert.ToBase64String(certificate.RawData),
                    certificate.Subject,
                    SamlCertificate.ThumbprintOf(certificate),
                    new DateTimeOffset(certificate.NotBefore.ToUniversalTime()),
                    new DateTimeOffset(certificate.NotAfter.ToUniversalTime())));
            }
        }

        return described;
    }
}
