using System.Security.Cryptography.X509Certificates;

namespace ODC.Platform.Shared.Signatures;

/// <summary>
/// Builds the chain of a certificate to given trust anchors (never the machine's own stores) at a given moment.
/// </summary>
public static class CertificateChains
{
    /// <summary>
    /// How long one revocation lookup may take.
    /// </summary>
    private static readonly TimeSpan RevocationTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Checks a certificate.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="extra">Other certificates to build the chain with (from the signature).</param>
    /// <param name="authorities">The CA certificates of the trust list: the self-signed ones are the roots, the rest are
    /// intermediates.</param>
    /// <param name="at">The moment the chain must have been valid.</param>
    /// <param name="checkRevocation">Whether to ask the CAs (OCSP, CRL) whether a certificate was revoked.</param>
    /// <returns>The outcome.</returns>
    public static CertificateTrustResult Check(
        X509Certificate2 certificate,
        X509Certificate2Collection extra,
        X509Certificate2Collection authorities,
        DateTimeOffset at,
        bool checkRevocation)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(extra);
        ArgumentNullException.ThrowIfNull(authorities);

        // The chain is built offline first: only a certificate that chains to the trust list sends the server to the
        // addresses written in it (OCSP, CRL), so a certificate anyone made never makes the server fetch where it says
        // (review R3-N04).
        var offline = Build(certificate, extra, authorities, at, X509RevocationMode.NoCheck);
        if (offline != CertificateTrustResult.Trusted || !checkRevocation)
        {
            return offline;
        }

        return Build(certificate, extra, authorities, at, X509RevocationMode.Online);
    }

    /// <summary>
    /// Builds the chain once.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="extra">Other certificates to build the chain with.</param>
    /// <param name="authorities">The CA certificates of the trust list.</param>
    /// <param name="at">The moment the chain must have been valid.</param>
    /// <param name="revocation">How revocation is checked.</param>
    /// <returns>The outcome.</returns>
    private static CertificateTrustResult Build(
        X509Certificate2 certificate,
        X509Certificate2Collection extra,
        X509Certificate2Collection authorities,
        DateTimeOffset at,
        X509RevocationMode revocation)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.DisableCertificateDownloads = true;
        chain.ChainPolicy.VerificationTime = at.UtcDateTime;
        chain.ChainPolicy.VerificationTimeIgnored = false;
        chain.ChainPolicy.RevocationMode = revocation;
        chain.ChainPolicy.RevocationFlag = X509RevocationFlag.ExcludeRoot;
        chain.ChainPolicy.UrlRetrievalTimeout = RevocationTimeout;
        foreach (var authority in authorities)
        {
            (authority.SubjectName.RawData.AsSpan().SequenceEqual(authority.IssuerName.RawData) ? chain.ChainPolicy.CustomTrustStore : chain.ChainPolicy.ExtraStore).Add(authority);
        }

        chain.ChainPolicy.ExtraStore.AddRange(extra);
        if (chain.Build(certificate))
        {
            return CertificateTrustResult.Trusted;
        }

        var problems = chain.ChainStatus.Select(static s => s.Status).Aggregate(X509ChainStatusFlags.NoError, static (all, s) => all | s);
        if (problems.HasFlag(X509ChainStatusFlags.Revoked))
        {
            return CertificateTrustResult.Revoked;
        }

        const X509ChainStatusFlags Unknown = X509ChainStatusFlags.RevocationStatusUnknown | X509ChainStatusFlags.OfflineRevocation;
        return (problems & ~Unknown) == X509ChainStatusFlags.NoError ? CertificateTrustResult.RevocationUnknown : CertificateTrustResult.Untrusted;
    }
}
