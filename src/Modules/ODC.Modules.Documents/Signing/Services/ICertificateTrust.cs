using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Whether a signer's certificate comes from a qualified trust service provider: the chain built to the CA
/// certificates of the trust list at the moment of signing (<see cref="QualifiedCertificateTrust"/>).
/// </summary>
internal interface ICertificateTrust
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

    /// <summary>
    /// Whether the trust list holds this very certificate, byte for byte (a time-stamping authority's:
    /// <see cref="TimeStampTokens.MayStamp"/>).
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether it does.</returns>
    bool IsListed(X509Certificate2 certificate);

    /// <summary>
    /// Every certificate the trust list holds: where the certificate of a time-stamping service is looked for when its
    /// token carries none (<see cref="TimeStampTokens.Verify"/>, review R3-D02). What is found there is judged like a
    /// carried one, by <see cref="IsListed"/> and <see cref="CheckAsync"/>.
    /// </summary>
    /// <returns>The certificates.</returns>
    X509Certificate2Collection AllListed();
}
