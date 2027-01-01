using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Identity.Auth.Saml.Domain;

/// <summary>
/// The rules of a certificate a provider signs with. It is pinned: its key alone is trusted, whoever issued it — providers sign
/// with certificates of their own making —, and only while the certificate is in force.
/// </summary>
public static class SamlCertificate
{
    /// <summary>The smallest RSA key.</summary>
    public const int MinRsaBits = 2048;

    /// <summary>The smallest key on an elliptic curve.</summary>
    public const int MinEcBits = 256;

    /// <summary>
    /// The label of a certificate in PEM.
    /// </summary>
    private const string PemLabel = "CERTIFICATE";

    /// <summary>
    /// Reads a certificate a person pasted.
    /// </summary>
    /// <param name="text">The certificate: base64 as in the metadata, or PEM.</param>
    /// <returns>The certificate as it is kept: base64 on one line.</returns>
    /// <exception cref="DomainException">It is no certificate, or its key is too weak.</exception>
    public static string Normalize(string? text)
    {
        using var certificate = Find(text)
            ?? throw new DomainException(Texts.T("Сертифікат підпису провайдера не вдалося прочитати. Вставте його у форматі PEM або Base64, без приватного ключа."));
        return HasStrongKey(certificate)
            ? Convert.ToBase64String(certificate.RawData)
            : throw new DomainException(Texts.T("Ключ сертифіката підпису провайдера не підходить: потрібен RSA щонайменше 2048 бітів або ECDSA щонайменше 256 бітів."));
    }

    /// <summary>
    /// Reads a certificate when it is one.
    /// </summary>
    /// <param name="text">The certificate: base64 or PEM.</param>
    /// <returns>The certificate, which the caller disposes of, or <see langword="null"/>.</returns>
    public static X509Certificate2? Find(string? text)
    {
        if (text?.Trim() is not { Length: > 0 and <= SamlSettings.CertificateMaxLength } value)
        {
            return null;
        }

        try
        {
            var encoded = value;
            if (value.StartsWith("-----", StringComparison.Ordinal))
            {
                // One certificate and nothing beside it: a private key pasted with it is refused, not kept.
                if (!PemEncoding.TryFind(value, out var fields) || value[fields.Label] != PemLabel || fields.Location.GetOffsetAndLength(value.Length).Length != value.Length)
                {
                    return null;
                }

                encoded = value[fields.Base64Data];
            }

            return X509CertificateLoader.LoadCertificate(Convert.FromBase64String(encoded));
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// The name a certificate is compared by: the SHA-256 of its bytes.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The digest in upper-case hexadecimal digits.</returns>
    public static string ThumbprintOf(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        return certificate.GetCertHashString(HashAlgorithmName.SHA256);
    }

    /// <summary>
    /// Whether the key of a certificate is one the cabinet checks signatures with.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The result.</returns>
    private static bool HasStrongKey(X509Certificate2 certificate)
    {
        try
        {
            using var rsa = certificate.GetRSAPublicKey();
            using var ecdsa = certificate.GetECDsaPublicKey();
            return rsa is { KeySize: >= MinRsaBits } || ecdsa is { KeySize: >= MinEcBits };
        }
        catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
        {
            return false;
        }
    }
}
