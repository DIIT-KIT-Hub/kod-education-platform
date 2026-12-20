using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// Writes real XAdES signatures (XML-DSig with XAdES signed properties, ETSI EN 319 132-1) with the keys of a test
/// authority's certificates: detached over files beside them, enveloping files in objects, a signature time-stamp over
/// the signature value, and the signatures file of an ASiC container. Each element is written with the namespaces it
/// uses, so its canonical form here is the one it has in the whole document.
/// </summary>
internal static class XadesFixture
{
    /// <summary>
    /// The XML-DSig namespace.
    /// </summary>
    public const string Ds = "http://www.w3.org/2000/09/xmldsig#";

    /// <summary>
    /// The XAdES 1.3.2 namespace.
    /// </summary>
    public const string XadesNamespace = "http://uri.etsi.org/01903/v1.3.2#";

    /// <summary>
    /// The XML name of SHA-256.
    /// </summary>
    public const string Sha256 = "http://www.w3.org/2001/04/xmlenc#sha256";

    /// <summary>
    /// The exclusive canonicalization.
    /// </summary>
    public const string ExclusiveC14N = "http://www.w3.org/2001/10/xml-exc-c14n#";

    /// <summary>
    /// The enveloped-signature transform.
    /// </summary>
    public const string EnvelopedTransform = "http://www.w3.org/2000/09/xmldsig#enveloped-signature";

    /// <summary>
    /// The base64 transform.
    /// </summary>
    public const string Base64Transform = "http://www.w3.org/2000/09/xmldsig#base64";

    /// <summary>
    /// Writes one XAdES signature.
    /// </summary>
    /// <param name="signer">The signer's certificate with its key (ECDSA or RSA).</param>
    /// <param name="files">The signed files (name and content).</param>
    /// <param name="options">How to write it (the defaults when null).</param>
    /// <returns>The <c>ds:Signature</c> element as text.</returns>
    public static string Signature(X509Certificate2 signer, IReadOnlyList<(string Name, byte[] Data)> files, XadesOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(signer);
        ArgumentNullException.ThrowIfNull(files);
        var o = options ?? new XadesOptions();
        var id = o.Id;
        var named = o.NamedCertificate ?? signer;
        var properties =
            $"<xades:SignedProperties xmlns:xades=\"{XadesNamespace}\" xmlns:ds=\"{Ds}\" Id=\"SP-{id}\"><xades:SignedSignatureProperties>"
            + $"<xades:SigningTime>{o.SigningTime.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}</xades:SigningTime>"
            + "<xades:SigningCertificateV2><xades:Cert><xades:CertDigest>"
            + $"<ds:DigestMethod Algorithm=\"{Sha256}\"/><ds:DigestValue>{Convert.ToBase64String(SHA256.HashData(named.RawData))}</ds:DigestValue>"
            + "</xades:CertDigest></xades:Cert></xades:SigningCertificateV2></xades:SignedSignatureProperties></xades:SignedProperties>";

        var references = new StringBuilder();
        var objects = new StringBuilder();
        for (var i = 0; i < files.Count; i++)
        {
            var (name, data) = files[i];
            if (o.Enveloped)
            {
                var digest = SHA256.HashData(Canonical(Encoding.UTF8.GetString(data), exclusive: true));
                references.Append(
                    CultureInfo.InvariantCulture,
                    $"<ds:Reference URI=\"\"><ds:Transforms><ds:Transform Algorithm=\"{EnvelopedTransform}\"/><ds:Transform Algorithm=\"{ExclusiveC14N}\"/></ds:Transforms>{Digest(digest)}</ds:Reference>");
            }
            else if (o.Enveloping)
            {
                var element = $"<ds:Object xmlns:ds=\"{Ds}\" Id=\"O{i}-{id}\">{Convert.ToBase64String(data)}</ds:Object>";
                objects.Append(element);
                var transforms = o.Base64 ? $"<ds:Transforms><ds:Transform Algorithm=\"{Base64Transform}\"/></ds:Transforms>" : string.Empty;
                var digest = o.Base64 ? SHA256.HashData(data) : SHA256.HashData(Canonical(element, exclusive: false));
                references.Append(CultureInfo.InvariantCulture, $"<ds:Reference URI=\"#O{i}-{id}\">{transforms}{Digest(digest)}</ds:Reference>");
            }
            else
            {
                var uri = o.EscapeNames ? Uri.EscapeDataString(name) : name;
                references.Append(CultureInfo.InvariantCulture, $"<ds:Reference URI=\"{uri}\">{Digest(SHA256.HashData(data))}</ds:Reference>");
            }
        }

        if (o.CoverProperties)
        {
            references.Append(
                CultureInfo.InvariantCulture,
                $"<ds:Reference Type=\"http://uri.etsi.org/01903#SignedProperties\" URI=\"#SP-{id}\"><ds:Transforms><ds:Transform Algorithm=\"{ExclusiveC14N}\"/></ds:Transforms>"
                + $"{Digest(SHA256.HashData(Canonical(properties, exclusive: true)))}</ds:Reference>");
        }

        bool ecdsa;
        using (var key = signer.GetECDsaPublicKey())
        {
            ecdsa = key is not null;
        }

        var method = o.Method ?? (ecdsa ? "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256" : "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256");
        var signedInfo =
            $"<ds:SignedInfo xmlns:ds=\"{Ds}\"><ds:CanonicalizationMethod Algorithm=\"{ExclusiveC14N}\"/><ds:SignatureMethod Algorithm=\"{method}\"/>"
            + references + "</ds:SignedInfo>";
        var value = Sign(signer, ecdsa, Canonical(signedInfo, exclusive: true));
        var signatureValue = $"<ds:SignatureValue xmlns:ds=\"{Ds}\" Id=\"SV-{id}\">{Convert.ToBase64String(value)}</ds:SignatureValue>";

        var unsigned = string.Empty;
        if (o.Stamp is { } stamp)
        {
            var token = stamp(Canonical(signatureValue, exclusive: true));
            unsigned = "<xades:UnsignedProperties><xades:UnsignedSignatureProperties><xades:SignatureTimeStamp>"
                + $"<ds:CanonicalizationMethod Algorithm=\"{ExclusiveC14N}\"/><xades:EncapsulatedTimeStamp>{Convert.ToBase64String(token)}</xades:EncapsulatedTimeStamp>"
                + "</xades:SignatureTimeStamp></xades:UnsignedSignatureProperties></xades:UnsignedProperties>";
        }

        var carried = string.Concat(new[] { signer }.Concat(o.Carried).Select(static c => $"<ds:X509Certificate>{Convert.ToBase64String(c.RawData)}</ds:X509Certificate>"));
        return $"<ds:Signature xmlns:ds=\"{Ds}\" Id=\"{id}\">{signedInfo}{signatureValue}"
            + $"<ds:KeyInfo><ds:X509Data>{carried}</ds:X509Data></ds:KeyInfo>"
            + $"<ds:Object><xades:QualifyingProperties xmlns:xades=\"{XadesNamespace}\" Target=\"#{id}\">{properties}{unsigned}</xades:QualifyingProperties></ds:Object>"
            + objects + "</ds:Signature>";
    }

    /// <summary>
    /// A standalone XAdES file of one signature.
    /// </summary>
    /// <param name="signature">The signature.</param>
    /// <returns>The bytes.</returns>
    public static byte[] File(string signature) => Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + signature);

    /// <summary>
    /// An XML document with an enveloped signature placed as the last child of its root (as the signing library writes
    /// it: its own XML declaration, the signature just before the root's end tag).
    /// </summary>
    /// <param name="document">The document without the declaration.</param>
    /// <param name="signature">The signature (<see cref="XadesOptions.Enveloped"/>).</param>
    /// <returns>The bytes.</returns>
    public static byte[] EnvelopedIn(string document, string signature)
    {
        ArgumentNullException.ThrowIfNull(document);
        var end = document.LastIndexOf("</", StringComparison.Ordinal);
        return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\" standalone=\"no\" ?>" + document[..end] + signature + document[end..]);
    }

    /// <summary>
    /// The signatures file of an ASiC container (<c>asic:XAdESSignatures</c>) holding signatures.
    /// </summary>
    /// <param name="signatures">The signatures.</param>
    /// <returns>The bytes.</returns>
    public static byte[] SignaturesFile(params string[] signatures) => Encoding.UTF8.GetBytes(
        $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><asic:XAdESSignatures xmlns:asic=\"http://uri.etsi.org/02918/v1.2.1#\" xmlns:ds=\"{Ds}\">"
        + string.Concat(signatures) + "</asic:XAdESSignatures>");

    /// <summary>
    /// The canonical form of an element written as text with the namespaces it uses.
    /// </summary>
    /// <param name="xml">The element.</param>
    /// <param name="exclusive">Whether the canonicalization is exclusive (else canonical XML 1.0).</param>
    /// <returns>The octets.</returns>
    public static byte[] Canonical(string xml, bool exclusive)
    {
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        document.LoadXml(xml);
        Transform transform = exclusive ? new XmlDsigExcC14NTransform() : new XmlDsigC14NTransform();
        transform.LoadInput(document);
        using var output = (Stream)transform.GetOutput(typeof(Stream));
        using var bytes = new MemoryStream();
        output.CopyTo(bytes);
        return bytes.ToArray();
    }

    /// <summary>
    /// The digest elements of a SHA-256 digest.
    /// </summary>
    /// <param name="digest">The digest.</param>
    /// <returns>The XML.</returns>
    private static string Digest(byte[] digest)
        => $"<ds:DigestMethod Algorithm=\"{Sha256}\"/><ds:DigestValue>{Convert.ToBase64String(digest)}</ds:DigestValue>";

    /// <summary>
    /// Signs canonical octets with the certificate's key (ECDSA as the IEEE P1363 pair XML-DSig asks for, RSA PKCS #1).
    /// </summary>
    /// <param name="signer">The certificate with its key.</param>
    /// <param name="ecdsa">Whether the key is ECDSA.</param>
    /// <param name="data">The octets.</param>
    /// <returns>The signature value.</returns>
    private static byte[] Sign(X509Certificate2 signer, bool ecdsa, byte[] data)
    {
        if (ecdsa)
        {
            using var key = signer.GetECDsaPrivateKey()!;
            return key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }

        using var rsa = signer.GetRSAPrivateKey()!;
        return rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }
}
