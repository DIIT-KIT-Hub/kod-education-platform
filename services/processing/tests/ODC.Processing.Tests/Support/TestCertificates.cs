using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ODC.Processing.Tests.Support;

/// <summary>
/// Makes certificates in memory, each run anew.
/// </summary>
internal static class TestCertificates
{
    /// <summary>
    /// Makes an authority.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <returns>The certificate with its key.</returns>
    public static X509Certificate2 Authority(string name)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, 0, critical: true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, critical: true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow.AddDays(30));
    }

    /// <summary>
    /// Issues a certificate, as two PEM texts.
    /// </summary>
    /// <param name="authority">Who issues it; <see langword="null"/>: it signs itself.</param>
    /// <param name="subject">The subject.</param>
    /// <param name="usage">What it is for.</param>
    /// <param name="isExpired">Whether its time is over.</param>
    /// <returns>The certificate and its key.</returns>
    public static (string Certificate, string Key) Issue(X509Certificate2? authority, string subject, string usage, bool isExpired = false)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(subject, key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: false, hasPathLengthConstraint: false, 0, critical: true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(usage)], critical: false));
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        request.CertificateExtensions.Add(names.Build());
        var from = DateTimeOffset.UtcNow.AddDays(-2);
        var until = DateTimeOffset.UtcNow.AddDays(isExpired ? -1 : 2);
        using var certificate = authority is null
            ? request.CreateSelfSigned(from, until)
            : request.Create(authority, from, until, RandomNumberGenerator.GetBytes(16));
        return (certificate.ExportCertificatePem(), key.ExportPkcs8PrivateKeyPem());
    }
}
