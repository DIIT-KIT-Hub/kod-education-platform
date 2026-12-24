using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The keys and digests the server accepts in a signature, its time-stamps and the certificates behind them (audit
/// SIG-08; ETSI TS 119 312, NIST SP 800-57):
/// <list type="table">
/// <listheader><term>Key</term><description>Accepted</description></listheader>
/// <item><term>RSA</term><description>2048 bits and longer (ETSI TS 119 312 recommends 3000 for signatures meant to last past 2028:
/// <see cref="MinRsaBits"/> moves there once the providers stop issuing shorter keys)</description></item>
/// <item><term>ECDSA</term><description>P-256, P-384, P-521</description></item>
/// <item><term>Digest</term><description>SHA-256, SHA-384, SHA-512</description></item>
/// <item><term>ДСТУ 4145</term><description>the curves of the trust list's certificates; the digest and the key are the provider's
/// library's to judge</description></item>
/// </list>
/// Everything else — SHA-1, MD5, short RSA keys, other curves, DSA — is refused.
/// </summary>
internal static class SignatureAlgorithms
{
    /// <summary>
    /// The shortest RSA key accepted.
    /// </summary>
    public const int MinRsaBits = 2048;

    /// <summary>
    /// The beginning of the identifiers of the national algorithms (ДСТУ 4145, ДСТУ 7564, ГОСТ 34.311).
    /// </summary>
    private const string NationalPrefix = "1.2.804.2.1.1.1.1.";

    /// <summary>
    /// The curves accepted.
    /// </summary>
    private static readonly string[] Curves = ["1.2.840.10045.3.1.7", "1.3.132.0.34", "1.3.132.0.35"];

    /// <summary>
    /// The digests of SHA-2, by their identifiers.
    /// </summary>
    private static readonly string[] Digests = [Oids.Sha256, Oids.Sha384, Oids.Sha512];

    /// <summary>
    /// Whether a digest is accepted: SHA-2 or a national one.
    /// </summary>
    /// <param name="oid">The digest's identifier.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsDigest(string? oid) => IsSha2(oid) || IsNational(oid);

    /// <summary>
    /// Whether a digest is one of SHA-2, which the server computes itself.
    /// </summary>
    /// <param name="oid">The digest's identifier.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsSha2(string? oid) => Array.IndexOf(Digests, oid) >= 0;

    /// <summary>
    /// Whether an identifier is of the national algorithms.
    /// </summary>
    /// <param name="oid">The identifier.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsNational(string? oid) => oid?.StartsWith(NationalPrefix, StringComparison.Ordinal) == true;

    /// <summary>
    /// Whether the key of a certificate is accepted.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsKey(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        if (IsNational(certificate.PublicKey.Oid.Value))
        {
            return true;
        }

        try
        {
            using var rsa = certificate.GetRSAPublicKey();
            if (rsa is not null)
            {
                return IsStrong(rsa);
            }

            using var ecdsa = certificate.GetECDsaPublicKey();
            return ecdsa is not null && IsStrong(ecdsa);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether an RSA key is long enough.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsStrong(RSA key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key.KeySize >= MinRsaBits;
    }

    /// <summary>
    /// Whether an ECDSA key is of an accepted curve.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsStrong(ECDsa key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var curve = key.ExportParameters(includePrivateParameters: false).Curve;

        // Windows names a curve only by its name.
        return curve.IsNamed && (Array.IndexOf(Curves, curve.Oid.Value) >= 0
            || curve.Oid.FriendlyName is "nistP256" or "nistP384" or "nistP521" or "ECDSA_P256" or "ECDSA_P384" or "ECDSA_P521");
    }
}
