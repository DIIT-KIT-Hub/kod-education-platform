using System.Security.Cryptography.X509Certificates;

namespace ODC.Platform.Shared.Signatures;

/// <summary>
/// Whether a signer's certificate comes from a qualified trust service provider: the chain built to the CA
/// certificates of the trust list at the moment of signing (implemented by the module Documents: <c>Signing/QualifiedCertificateTrust</c>).
/// </summary>
public interface ICertificateTrust
{
    /// <summary>
    /// Checks a certificate.
    /// </summary>
    /// <param name="certificate">The signer's certificate.</param>
    /// <param name="extra">Other certificates the signature carries (intermediate CAs).</param>
    /// <param name="at">The moment of signing.</param>
    /// <returns>The outcome.</returns>
    CertificateTrustResult Check(X509Certificate2 certificate, X509Certificate2Collection extra, DateTimeOffset at);
}
