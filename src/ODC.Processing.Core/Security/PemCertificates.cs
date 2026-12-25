using System.Security.Cryptography.X509Certificates;

namespace ODC.Processing.Core.Security;

/// <summary>
/// Reads the certificates of the mutual TLS from PEM files.
/// </summary>
public static class PemCertificates
{
    /// <summary>
    /// Reads a certificate with its private key.
    /// </summary>
    /// <param name="certificatePath">The PEM file of the certificate.</param>
    /// <param name="keyPath">The PEM file of its key (not encrypted).</param>
    /// <returns>The certificate, able to sign.</returns>
    public static X509Certificate2 LoadWithKey(string certificatePath, string keyPath)
    {
        var certificate = X509Certificate2.CreateFromPemFile(certificatePath, keyPath);
        if (!OperatingSystem.IsWindows())
        {
            return certificate;
        }

        // The TLS of Windows takes no key that lives in memory alone.
        using (certificate)
        {
            return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pfx), password: null);
        }
    }

    /// <summary>
    /// Gives the common name of a certificate's subject, when it has exactly one and it stands alone in its part of the name.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The name, or <see langword="null"/>: never another part of the subject in its place.</returns>
    public static string? CommonNameOf(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        string? found = null;
        foreach (var part in certificate.SubjectName.EnumerateRelativeDistinguishedNames())
        {
            if (part.HasMultipleElements)
            {
                return null;
            }

            if (part.GetSingleElementType().Value != "2.5.4.3")
            {
                continue;
            }

            if (found is not null)
            {
                return null;
            }

            found = part.GetSingleElementValue();
        }

        return found;
    }
}
