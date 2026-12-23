using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Builds the chain of a certificate to given trust anchors (never the machine's own stores) at a given moment.
/// </summary>
internal static class CertificateChains
{
    /// <summary>
    /// Builds the chain of a certificate, offline: whether a certificate of it was revoked is asked of the CAs afterwards,
    /// about the chain found.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="extra">Other certificates to build the chain with (from the signature).</param>
    /// <param name="authorities">The CA certificates of the trust list: the self-signed ones are the roots, the rest are
    /// intermediates.</param>
    /// <param name="at">The moment the chain must have been valid.</param>
    /// <returns><see cref="CertificateTrustResult.Trusted"/> with the chain from the certificate to its root, or
    /// <see cref="CertificateTrustResult.Untrusted"/> with none.</returns>
    public static (CertificateTrustResult Result, IReadOnlyList<X509Certificate2> Chain) Check(
        X509Certificate2 certificate,
        X509Certificate2Collection extra,
        X509Certificate2Collection authorities,
        DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(extra);
        ArgumentNullException.ThrowIfNull(authorities);

        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.DisableCertificateDownloads = true;
        chain.ChainPolicy.VerificationTime = at.UtcDateTime;
        chain.ChainPolicy.VerificationTimeIgnored = false;
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        foreach (var authority in authorities)
        {
            (authority.SubjectName.RawData.AsSpan().SequenceEqual(authority.IssuerName.RawData) ? chain.ChainPolicy.CustomTrustStore : chain.ChainPolicy.ExtraStore).Add(authority);
        }

        chain.ChainPolicy.ExtraStore.AddRange(extra);

        // Copies: the chain's own certificates live as long as the chain.
        return chain.Build(certificate)
            ? (CertificateTrustResult.Trusted, [.. chain.ChainElements.Select(static e => X509CertificateLoader.LoadCertificate(e.Certificate.RawData))])
            : (CertificateTrustResult.Untrusted, []);
    }
}
