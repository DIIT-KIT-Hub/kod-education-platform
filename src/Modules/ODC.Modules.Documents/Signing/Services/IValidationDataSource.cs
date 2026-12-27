using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Gathers the validation data of a certificate for a long-term copy: the chain to the root of the trust list and the answers of the
/// authorities about each certificate of it, kept byte for byte as they were verified (<see cref="CertificateStatus"/>).
/// </summary>
internal interface IValidationDataSource
{
    /// <summary>
    /// Checks a certificate like <see cref="ICertificateTrust.CheckAsync"/> and keeps what proves the outcome.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="extra">Other certificates to build the chain with.</param>
    /// <param name="at">The moment the chain must have been valid.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome, and the data when it is <see cref="CertificateTrustResult.Trusted"/> (else nothing).</returns>
    Task<(CertificateTrustResult Result, CertificateEvidence Evidence)> GatherAsync(X509Certificate2 certificate, X509Certificate2Collection extra, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>
    /// The certificates between a certificate and the root of the trust list, without asking anybody.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="extra">Other certificates to build the chain with.</param>
    /// <param name="at">The moment the chain must have been valid.</param>
    /// <returns>The chain; nothing when it cannot be built here (a national algorithm).</returns>
    CertificateEvidence ChainOf(X509Certificate2 certificate, X509Certificate2Collection extra, DateTimeOffset at);
}
