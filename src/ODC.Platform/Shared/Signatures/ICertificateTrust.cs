using System.Security.Cryptography.X509Certificates;

namespace ODC.Platform.Shared.Signatures;

/// <summary>
/// Whether a signer's certificate comes from a qualified trust service provider: the chain built to the CA
/// certificates of the trust list at the moment of signing (implemented by the module Documents: <c>Signing/QualifiedCertificateTrust</c>).
/// </summary>
public interface ICertificateTrust
{
    /// <summary>
    /// Checks a certificate: its chain, and with the CAs whether anything in it was revoked.
    /// </summary>
    /// <param name="certificate">The signer's certificate.</param>
    /// <param name="extra">Other certificates the signature carries (intermediate CAs).</param>
    /// <param name="at">The moment of signing.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    Task<CertificateTrustResult> CheckAsync(X509Certificate2 certificate, X509Certificate2Collection extra, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>
    /// Whether a signature may carry a certificate: a certification authority's (or one that takes a listed
    /// authority's name or key identifier) only when it is, byte for byte, one of the trust list. A verifier that reads
    /// the signature could otherwise build a chain through an authority its author made.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether it may.</returns>
    bool MayBeCarried(X509Certificate2 certificate);
}
