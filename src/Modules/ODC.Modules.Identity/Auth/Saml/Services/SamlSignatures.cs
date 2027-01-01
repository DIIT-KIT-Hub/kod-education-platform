using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;
using ODC.Modules.Identity.Auth.Saml.Domain;

namespace ODC.Modules.Identity.Auth.Saml.Services;

/// <summary>
/// Checks an enveloped XML signature of SAML 2.0 (Core §5.4) with the pinned certificates. The form is fixed, and every other is
/// refused before anything is computed: one reference, which names the very element the signature stands in; the enveloped
/// transform, then the exclusive canonicalization; SHA-2 with RSA or ECDSA. What the signature itself says of its key
/// (<c>KeyInfo</c>) is never read. The caller gets the element read again from the bytes that were hashed, so nothing that is
/// not signed can be taken for it (signature wrapping).
/// </summary>
/// <remarks>
/// The form is read here and not by <see cref="SignedXml"/>, which looks for an element by its identifier itself, takes more
/// algorithms and transforms than these, and does not give the bytes it hashed.
/// </remarks>
internal static class SamlSignatures
{
    /// <summary>
    /// The algorithms of the signature: whether the key is an RSA one, and the digest.
    /// </summary>
    private static readonly Dictionary<string, (bool IsRsa, HashAlgorithmName Hash)> Methods = new(StringComparer.Ordinal)
    {
        ["http://www.w3.org/2001/04/xmldsig-more#rsa-sha256"] = (true, HashAlgorithmName.SHA256),
        ["http://www.w3.org/2001/04/xmldsig-more#rsa-sha384"] = (true, HashAlgorithmName.SHA384),
        ["http://www.w3.org/2001/04/xmldsig-more#rsa-sha512"] = (true, HashAlgorithmName.SHA512),
        ["http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256"] = (false, HashAlgorithmName.SHA256),
        ["http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha384"] = (false, HashAlgorithmName.SHA384),
        ["http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha512"] = (false, HashAlgorithmName.SHA512),
    };

    /// <summary>
    /// The algorithms of the digest.
    /// </summary>
    private static readonly Dictionary<string, HashAlgorithmName> Digests = new(StringComparer.Ordinal)
    {
        ["http://www.w3.org/2001/04/xmlenc#sha256"] = HashAlgorithmName.SHA256,
        ["http://www.w3.org/2001/04/xmldsig-more#sha384"] = HashAlgorithmName.SHA384,
        ["http://www.w3.org/2001/04/xmlenc#sha512"] = HashAlgorithmName.SHA512,
    };

    /// <summary>
    /// Checks the signature right under an element.
    /// </summary>
    /// <param name="element">The element, whose identifier is the only one of its value in the document.</param>
    /// <param name="certificates">The pinned certificates in force.</param>
    /// <returns>The signed element, or why the signature was refused.</returns>
    public static SamlSigned Check(XmlElement element, IReadOnlyCollection<X509Certificate2> certificates)
    {
        // Exactly these parts in this order: no object, no second reference, nothing between them.
        if (SamlXml.Single(element, "Signature", SamlNames.Signature) is not { } signature
            || Parts(signature, "SignedInfo", "SignatureValue") is not [var signedInfo, var signatureValue]
            || Parts(signedInfo, "CanonicalizationMethod", "SignatureMethod", "Reference") is not [var canonicalization, var signatureMethod, var reference]
            || Parts(reference, "Transforms", "DigestMethod", "DigestValue") is not [var transforms, var digestMethod, var digestValue]
            || Parts(transforms, "Transform", "Transform") is not [var enveloped, var exclusive])
        {
            return Refused("signature-form");
        }

        if (element.GetAttribute("ID") is not { Length: > 0 } id || reference.GetAttribute("URI") != "#" + id)
        {
            return Refused("signature-reference");
        }

        if (AlgorithmOf(enveloped) != SamlNames.EnvelopedSignature || AlgorithmOf(exclusive) != SamlNames.ExclusiveC14N || AlgorithmOf(canonicalization) != SamlNames.ExclusiveC14N)
        {
            return Refused("signature-transform");
        }

        if (!Methods.TryGetValue(AlgorithmOf(signatureMethod), out var method) || !Digests.TryGetValue(AlgorithmOf(digestMethod), out var digest))
        {
            return Refused("signature-algorithm");
        }

        if (Decode(digestValue) is not { } expected || Decode(signatureValue) is not { } value)
        {
            return Refused("signature-form");
        }

        var content = Canonical(element, exclusive, withoutSignature: true);
        if (!CryptographicOperations.FixedTimeEquals(CryptographicOperations.HashData(digest, content), expected))
        {
            return Refused("signature-digest");
        }

        var signed = Canonical(signedInfo, canonicalization, withoutSignature: false);
        if (!certificates.Any(certificate => IsSigned(certificate, method.IsRsa, method.Hash, signed, value)))
        {
            return Refused("signature");
        }

        return SamlXml.Read(Encoding.UTF8.GetString(content))?.DocumentElement is { } read ? new SamlSigned(read, null) : Refused("signature-form");
    }

    /// <summary>
    /// The outcome of a refused signature.
    /// </summary>
    /// <param name="problem">Why.</param>
    /// <returns>The outcome.</returns>
    private static SamlSigned Refused(string problem) => new(null, problem);

    /// <summary>
    /// The parts of an element of a signature when they are exactly those expected, in their order; a <c>KeyInfo</c> at the end
    /// is left out.
    /// </summary>
    /// <param name="parent">The element.</param>
    /// <param name="names">The local names.</param>
    /// <returns>The parts, or nothing when others stand there.</returns>
    private static List<XmlElement> Parts(XmlElement parent, params ReadOnlySpan<string> names)
    {
        var parts = SamlXml.Children(parent);
        if (parent.LocalName == "Signature" && parts.Count == names.Length + 1 && SamlXml.Is(parts[^1], "KeyInfo", SamlNames.Signature))
        {
            parts.RemoveAt(parts.Count - 1);
        }

        if (parts.Count != names.Length)
        {
            return [];
        }

        for (var i = 0; i < names.Length; i++)
        {
            if (!SamlXml.Is(parts[i], names[i], SamlNames.Signature))
            {
                return [];
            }
        }

        return parts;
    }

    /// <summary>
    /// The algorithm an element names.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The identifier, empty when there is none.</returns>
    private static string AlgorithmOf(XmlElement element) => element.GetAttribute("Algorithm");

    /// <summary>
    /// Decodes the base64 of an element.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The bytes, or <see langword="null"/>.</returns>
    private static byte[]? Decode(XmlElement element)
    {
        try
        {
            return SamlXml.TextOf(element) is { } text ? Convert.FromBase64String(text) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Canonicalizes an element by the exclusive method, as a part of its document: with the namespaces declared around it, of
    /// which the method writes those the element uses or the signature lists.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="method">The element that names the method and its list of prefixes.</param>
    /// <param name="withoutSignature">Whether the signature right under the element is left out.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Canonical(XmlElement element, XmlElement method, bool withoutSignature)
    {
        var subset = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        var copy = (XmlElement)subset.ImportNode(element, deep: true);
        for (var ancestor = element.ParentNode as XmlElement; ancestor is not null; ancestor = ancestor.ParentNode as XmlElement)
        {
            foreach (var declaration in ancestor.Attributes.OfType<XmlAttribute>().Where(static a => a.NamespaceURI == SamlNames.Xmlns))
            {
                if (!copy.HasAttribute(declaration.Name))
                {
                    copy.SetAttributeNode((XmlAttribute)subset.ImportNode(declaration, deep: true));
                }
            }
        }

        subset.AppendChild(copy);
        if (withoutSignature && SamlXml.Single(copy, "Signature", SamlNames.Signature) is { } signature)
        {
            copy.RemoveChild(signature);
        }

        var prefixes = SamlXml.Single(method, "InclusiveNamespaces", SamlNames.ExclusiveC14N)?.GetAttribute("PrefixList");
        var transform = new XmlDsigExcC14NTransform(includeComments: false, string.IsNullOrWhiteSpace(prefixes) ? null : prefixes);
        transform.LoadInput(subset);
        using var output = (Stream)transform.GetOutput(typeof(Stream));
        using var bytes = new MemoryStream();
        output.CopyTo(bytes);
        return bytes.ToArray();
    }

    /// <summary>
    /// Checks the value of a signature with the key of a certificate.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="isRsa">Whether the algorithm is one of RSA.</param>
    /// <param name="hash">The digest of the algorithm.</param>
    /// <param name="data">The signed bytes.</param>
    /// <param name="value">The value.</param>
    /// <returns>Whether that key signed them.</returns>
    private static bool IsSigned(X509Certificate2 certificate, bool isRsa, HashAlgorithmName hash, byte[] data, byte[] value)
    {
        try
        {
            if (isRsa)
            {
                using var rsa = certificate.GetRSAPublicKey();
                return rsa is { KeySize: >= SamlCertificate.MinRsaBits } && rsa.VerifyData(data, value, hash, RSASignaturePadding.Pkcs1);
            }

            // The value of XML Signature is both numbers side by side, which is the format .NET expects.
            using var ecdsa = certificate.GetECDsaPublicKey();
            return ecdsa is { KeySize: >= SamlCertificate.MinEcBits } && ecdsa.VerifyData(data, value, hash);
        }
        catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
        {
            return false;
        }
    }
}
