using System.Buffers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// Tells until when a stored signature can be verified by the certificates it carries alone: the earliest end among the
/// signer's certificate, the CAs' and those of the time-stamps. It is a cautious estimate for planning — a signature with a
/// time-stamp usually outlives its signer's certificate — and verifies nothing: the file was verified when it was received.
/// </summary>
internal static class SignatureValidity
{
    /// <summary>
    /// The usage of a certificate that only answers questions about others (OCSP); it is short-lived by design and its end
    /// takes nothing from the signature.
    /// </summary>
    private const string OcspSigning = "1.3.6.1.5.5.7.3.9";

    /// <summary>
    /// Works out the moment.
    /// </summary>
    /// <param name="format">The format of the signature.</param>
    /// <param name="content">The signature file, or <see langword="null"/> when it could not be read.</param>
    /// <param name="signerValidTo">The end of the signer's certificate as the cabinet keeps it.</param>
    /// <returns>The moment, or <see langword="null"/> when no certificate tells one.</returns>
    public static DateTimeOffset? Until(SignatureFormat format, byte[]? content, DateTimeOffset? signerValidTo)
    {
        var until = signerValidTo;
        if (content is null)
        {
            return until;
        }

        foreach (var raw in CertificatesOf(format, content))
        {
            if (EndOf(raw) is { } end && (until is null || end < until))
            {
                until = end;
            }
        }

        return until;
    }

    /// <summary>
    /// Works out the moment for a long-term copy: its newest archive time-stamp covers everything before it, so only the end of that
    /// authority's certificate counts.
    /// </summary>
    /// <param name="copy">The copy.</param>
    /// <returns>The moment, or <see langword="null"/> while there is no copy.</returns>
    public static DateTimeOffset? Until(LongTermCopy copy)
    {
        ArgumentNullException.ThrowIfNull(copy);
        return copy.AuthorityValidUntil;
    }

    /// <summary>
    /// The certificates a signature file carries.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="content">The file.</param>
    /// <returns>The encoded certificates that could be read.</returns>
    private static IEnumerable<byte[]> CertificatesOf(SignatureFormat format, byte[] content) => format switch
    {
        SignatureFormat.PAdES => OfPdf(content),
        SignatureFormat.XAdES => OfXml(content),
        SignatureFormat.AsicS or SignatureFormat.AsicE => (SafeZip.Read(content) ?? []).SelectMany(static e => OfEntry(e.Key, e.Value)),
        _ => CarriedCertificates.OfCms(content) ?? [],
    };

    /// <summary>
    /// The certificates of an entry of an ASiC container.
    /// </summary>
    /// <param name="name">The name of the entry.</param>
    /// <param name="content">Its content.</param>
    /// <returns>The certificates.</returns>
    private static IEnumerable<byte[]> OfEntry(string name, byte[] content)
    {
        if (!name.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        if (name.EndsWith(".p7s", StringComparison.OrdinalIgnoreCase))
        {
            return CarriedCertificates.OfCms(content) ?? [];
        }

        return name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ? OfXml(content) : [];
    }

    /// <summary>
    /// The certificates of the signatures of a PDF: of every hexadecimal <c>/Contents</c> that is a CMS value.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <returns>The certificates.</returns>
    private static List<byte[]> OfPdf(byte[] content)
    {
        List<byte[]> found = [];
        var position = 0;
        while (content.AsSpan(position).IndexOf("/Contents"u8) is >= 0 and var next)
        {
            position += next + "/Contents"u8.Length;
            var rest = content.AsSpan(position);
            var start = rest.IndexOfAnyExcept(" \t\r\n"u8);
            if (start < 0 || rest[start] != (byte)'<')
            {
                continue;
            }

            var hex = rest[(start + 1)..];
            var end = hex.IndexOf((byte)'>');
            if (end <= 0 || end % 2 != 0)
            {
                continue;
            }

            var cms = new byte[end / 2];
            if (Convert.FromHexString(hex[..end], cms, out _, out _) == OperationStatus.Done)
            {
                found.AddRange(CarriedCertificates.OfCms(cms) ?? []);
            }

            position += start + 1 + end;
        }

        return found;
    }

    /// <summary>
    /// The certificates of a XAdES signature, those of its time-stamps too.
    /// </summary>
    /// <param name="content">The XML.</param>
    /// <returns>The certificates read before the end or the first thing that cannot be read.</returns>
    private static List<byte[]> OfXml(byte[] content)
    {
        List<byte[]> found = [];
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(content, writable: false), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var isRead = reader.Read();
            while (isRead)
            {
                if (reader.NodeType != XmlNodeType.Element || reader.LocalName is not ("X509Certificate" or "EncapsulatedX509Certificate" or "EncapsulatedTimeStamp"))
                {
                    isRead = reader.Read();
                    continue;
                }

                var isStamp = string.Equals(reader.LocalName, "EncapsulatedTimeStamp", StringComparison.Ordinal);
                var value = Convert.FromBase64String(reader.ReadElementContentAsString());
                found.AddRange(isStamp ? CarriedCertificates.OfCms(value) ?? [] : [value]);
                isRead = !reader.EOF;
            }
        }
        catch (Exception exception) when (exception is XmlException or FormatException)
        {
            return found;
        }

        return found;
    }

    /// <summary>
    /// The end of a certificate.
    /// </summary>
    /// <param name="raw">The encoded certificate.</param>
    /// <returns>The moment, or <see langword="null"/> for one that cannot be read or does not count.</returns>
    private static DateTimeOffset? EndOf(byte[] raw)
    {
        try
        {
            using var certificate = X509CertificateLoader.LoadCertificate(raw);
            var usages = certificate.Extensions.OfType<X509EnhancedKeyUsageExtension>().SelectMany(static e => e.EnhancedKeyUsages.Cast<Oid>()).ToList();
            var onlyAnswers = usages.Count > 0 && usages.TrueForAll(static u => string.Equals(u.Value, OcspSigning, StringComparison.Ordinal));
            return onlyAnswers ? null : new DateTimeOffset(certificate.NotAfter.ToUniversalTime());
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
