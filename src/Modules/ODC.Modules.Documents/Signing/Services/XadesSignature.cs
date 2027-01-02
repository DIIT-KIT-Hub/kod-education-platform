using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// One XML signature (XAdES, ETSI EN 319 132-1, on XML-DSig) of a file: a standalone XAdES file (detached or holding
/// its data) or a signatures file of an ASiC container. It reads what the signature claims — its references, the
/// signer's certificate among those it carries, the signing time and certificate of its signed properties, the signature
/// time-stamp — ties the references to the signed files (<see cref="Bind"/>), resolves what every reference covers
/// (<see cref="Cover"/>) and, for SHA-2 with an RSA or ECDSA key, verifies it here in full (<see cref="VerifyHere"/>):
/// every reference's digest, the signed properties among them, the signing certificate's digest and the value over the
/// canonical <c>SignedInfo</c>. A signature of the national algorithms is verified by the provider's library
/// (<see cref="INationalSignatures.VerifyXmlAsync"/>), but only once <see cref="Cover"/> passed
/// for it too (review R3-W05): the library gets no signature the server would not have processed itself within the
/// budget.
/// A reference is resolved only inside the file, by an identifier no other element has (signature wrapping), and never
/// by an outside address: an outside URI is one of the signed files. Everything is read within the check's
/// <see cref="XadesBudget"/> (review R3-Q03): the file was loaded by <see cref="XadesDocument"/>, a signature has at
/// most <see cref="XadesLimits.MaxReferences"/> references, <see cref="XadesLimits.MaxObjects"/> objects and
/// <see cref="XadesLimits.MaxCertificates"/> certificates, and every loop counts against it. So does every byte its
/// transforms and digests process (review R3-V02): each canonical form, each base64 text decoded and each byte hashed.
/// No element is referenced twice (a reference repeating another is refused as too complex), an object's text is
/// decoded once for the whole check, and a reference of the signed properties' type (or to signed properties) that
/// points at anything but the signature's own signed properties fails the signature before anything of it is processed.
/// </summary>
internal sealed partial class XadesSignature
{
    /// <summary>
    /// The XML-DSig namespace.
    /// </summary>
    public const string Ds = "http://www.w3.org/2000/09/xmldsig#";

    /// <summary>
    /// The beginning of the XAdES namespaces (1.3.2 and 1.4.1).
    /// </summary>
#pragma warning disable S5332 // A namespace, not an address: nothing is loaded from it.
    private const string Xades = "http://uri.etsi.org/01903/";
#pragma warning restore S5332

    /// <summary>
    /// The type of the reference to the signed properties.
    /// </summary>
#pragma warning disable S5332 // A type's name, not an address.
    private const string SignedPropertiesType = "http://uri.etsi.org/01903#SignedProperties";
#pragma warning restore S5332

    /// <summary>
    /// The namespace of the exclusive canonicalization's list of inclusive prefixes.
    /// </summary>
    private const string ExclusiveC14N = "http://www.w3.org/2001/10/xml-exc-c14n#";

    /// <summary>
    /// The base64 transform (the data of an object as its text, decoded).
    /// </summary>
    private const string Base64Transform = "http://www.w3.org/2000/09/xmldsig#base64";

    /// <summary>
    /// The transform of an enveloped signature: the document it lies in, without the signature.
    /// </summary>
    private const string EnvelopedTransform = "http://www.w3.org/2000/09/xmldsig#enveloped-signature";

    /// <summary>
    /// The canonical XML 1.0 (the default of a reference to elements).
    /// </summary>
    private const string C14N = "http://www.w3.org/TR/2001/REC-xml-c14n-20010315";

    /// <summary>
    /// The namespace of the namespace declarations.
    /// </summary>
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    /// <summary>
    /// The digests computed here, by algorithm URI.
    /// </summary>
    private static readonly Dictionary<string, HashAlgorithmName> Digests = new(StringComparer.Ordinal)
    {
        ["http://www.w3.org/2001/04/xmlenc#sha256"] = HashAlgorithmName.SHA256,
        ["http://www.w3.org/2001/04/xmldsig-more#sha384"] = HashAlgorithmName.SHA384,
        ["http://www.w3.org/2001/04/xmlenc#sha512"] = HashAlgorithmName.SHA512,
    };

    /// <summary>
    /// The signature methods verified here, by algorithm URI: whether the key is ECDSA (else RSA), and the hash.
    /// </summary>
    private static readonly Dictionary<string, (bool Ecdsa, HashAlgorithmName Hash)> Methods = new(StringComparer.Ordinal)
    {
        ["http://www.w3.org/2001/04/xmldsig-more#rsa-sha256"] = (false, HashAlgorithmName.SHA256),
        ["http://www.w3.org/2001/04/xmldsig-more#rsa-sha384"] = (false, HashAlgorithmName.SHA384),
        ["http://www.w3.org/2001/04/xmldsig-more#rsa-sha512"] = (false, HashAlgorithmName.SHA512),
        ["http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256"] = (true, HashAlgorithmName.SHA256),
        ["http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha384"] = (true, HashAlgorithmName.SHA384),
        ["http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha512"] = (true, HashAlgorithmName.SHA512),
    };

    /// <summary>
    /// The canonicalizations understood, by algorithm URI: whether comments stay and whether it is exclusive. Canonical
    /// XML 1.1 differs from 1.0 only in <c>xml:</c> attributes, which a file using them does not pass
    /// (<see cref="Canonical(XmlElement, string, string?, XadesDocument)"/>).
    /// </summary>
    private static readonly Dictionary<string, (bool Comments, bool Exclusive)> Canonicalizations = new(StringComparer.Ordinal)
    {
        [C14N] = (false, false),
        ["http://www.w3.org/TR/2001/REC-xml-c14n-20010315#WithComments"] = (true, false),
        ["http://www.w3.org/2006/12/xml-c14n11"] = (false, false),
        ["http://www.w3.org/2006/12/xml-c14n11#WithComments"] = (true, false),
        [ExclusiveC14N] = (false, true),
        ["http://www.w3.org/2001/10/xml-exc-c14n#WithComments"] = (true, true),
    };

    /// <summary>
    /// The file the signature lies in.
    /// </summary>
    private readonly XadesDocument _document;

    /// <summary>
    /// The signature's <c>SignedInfo</c>.
    /// </summary>
    private readonly XmlElement _signedInfo;

    /// <summary>
    /// The canonicalization of <c>SignedInfo</c>.
    /// </summary>
    private readonly XmlElement _canonicalization;

    /// <summary>
    /// The signature value.
    /// </summary>
    private readonly byte[] _value;

    /// <summary>
    /// The signed properties (<c>xades:SignedProperties</c>), if any.
    /// </summary>
    private readonly XmlElement? _signedProperties;

    /// <summary>
    /// The digest of the signing certificate the signed properties name (algorithm, value), if any.
    /// </summary>
    private readonly (string Method, byte[] Value)? _certificateDigest;

    /// <summary>
    /// The bytes the text of each object a reference points at decodes to (<see langword="null"/> when it is no base64),
    /// so the binding and the verification decode an object once (review R3-V02).
    /// </summary>
    private readonly Dictionary<XmlElement, byte[]?> _held = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="XadesSignature"/> class.
    /// </summary>
    /// <param name="document">The file the signature lies in.</param>
    /// <param name="element">The <c>ds:Signature</c> element.</param>
    /// <param name="index">Its index among the signatures of the file.</param>
    /// <param name="signedInfo">Its <c>SignedInfo</c>.</param>
    /// <param name="canonicalization">The canonicalization of <c>SignedInfo</c>.</param>
    /// <param name="method">The signature method.</param>
    /// <param name="references">The references.</param>
    /// <param name="value">The signature value.</param>
    /// <param name="signedProperties">The signed properties.</param>
    /// <param name="certificateDigest">The digest of the signing certificate.</param>
    private XadesSignature(
        XadesDocument document,
        XmlElement element,
        int index,
        XmlElement signedInfo,
        XmlElement canonicalization,
        string method,
        IReadOnlyList<Reference> references,
        byte[] value,
        XmlElement? signedProperties,
        (string Method, byte[] Value)? certificateDigest)
    {
        _document = document;
        Element = element;
        Index = index;
        _signedInfo = signedInfo;
        _canonicalization = canonicalization;
        Method = method;
        References = references;
        _value = value;
        _signedProperties = signedProperties;
        _certificateDigest = certificateDigest;
    }

    /// <summary>
    /// Gets the <c>ds:Signature</c> element.
    /// </summary>
    public XmlElement Element { get; }

    /// <summary>
    /// Gets the budget of the check the signature is read for (its verification counts against it too).
    /// </summary>
    public XadesBudget Budget => _document.Budget;

    /// <summary>
    /// Gets the index of the signature among the signatures of its file, in document order.
    /// </summary>
    public int Index { get; }

    /// <summary>
    /// Gets the signature method (an algorithm URI).
    /// </summary>
    public string Method { get; }

    /// <summary>
    /// Gets a value indicating whether the signature method is one of ДСТУ 4145 (with ДСТУ 7564 or ГОСТ 34.311), which
    /// the provider's library verifies.
    /// </summary>
    public bool IsNational => Method.StartsWith("http://www.w3.org/2001/04/xmldsig-more#dstu4145-", StringComparison.Ordinal);

    /// <summary>
    /// Gets the references of <c>SignedInfo</c>.
    /// </summary>
    public IReadOnlyList<Reference> References { get; }

    /// <summary>
    /// Gets the signature's value, decoded.
    /// </summary>
    public ReadOnlyMemory<byte> Value => _value;

    /// <summary>
    /// Gets the signer's certificate: the one whose digest the signed properties name, else the only end-entity
    /// certificate the signature carries; <see langword="null"/> when there is none.
    /// </summary>
    public X509Certificate2? Signer { get; private init; }

    /// <summary>
    /// Gets every other certificate the signature carries (its key information and its validation data).
    /// </summary>
    public X509Certificate2Collection Carried { get; private init; } = [];

    /// <summary>
    /// Gets the signing time of the signed properties, if any.
    /// </summary>
    public DateTimeOffset? SigningTime { get; private init; }

    /// <summary>
    /// Gets a value indicating whether the server verifies the signature itself (SHA-2 with RSA or ECDSA); the others are
    /// left to the provider's library.
    /// </summary>
    public bool IsVerifiableHere => Methods.ContainsKey(Method);

    /// <summary>
    /// Reads a signature of a document.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="element">The <c>ds:Signature</c> element.</param>
    /// <param name="index">Its index among the signatures of the file.</param>
    /// <returns>The signature, or <see langword="null"/> when it cannot be read.</returns>
    /// <exception cref="XadesLimitException">The signature goes beyond a limit, or two of its references point at the same
    /// element of the file.</exception>
    public static XadesSignature? Read(XadesDocument document, XmlElement element, int index)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(element);
        var budget = document.Budget;
        if (Child(element, "SignedInfo", Ds) is not { } signedInfo
            || Child(signedInfo, "CanonicalizationMethod", Ds) is not { } canonicalization
            || Child(signedInfo, "SignatureMethod", Ds)?.GetAttribute("Algorithm") is not { Length: > 0 } method
            || Base64(Child(element, "SignatureValue", Ds)?.InnerText, budget) is not { } value)
        {
            return null;
        }

        var listed = Children(signedInfo, "Reference", Ds);
        XadesBudget.AtMost(listed.Count, budget.Limits.MaxReferences, "references");
        XadesBudget.AtMost(Children(element, "Object", Ds).Count, budget.Limits.MaxObjects, "objects");
        var references = new List<Reference>();
        var pointedAt = new HashSet<string>(StringComparer.Ordinal);
        foreach (var reference in listed)
        {
            budget.Step();
            var transforms = Child(reference, "Transforms", Ds) is { } list ? Children(list, "Transform", Ds) : [];
            if (Child(reference, "DigestMethod", Ds)?.GetAttribute("Algorithm") is not { Length: > 0 } digestMethod
                || Base64(Child(reference, "DigestValue", Ds)?.InnerText, budget) is not { } digest)
            {
                return null;
            }

            var uri = reference.HasAttribute("URI") ? reference.GetAttribute("URI") : null;

            // A signature names each element it covers once (review R3-V02): a reference repeating another would have the
            // same element decoded or canonicalized and hashed again, by the server and by the provider's library alike.
            if (uri is { Length: > 1 } && uri[0] == '#' && !pointedAt.Add(uri))
            {
                throw new XadesLimitException("Two references point at the same element.");
            }

            references.Add(new Reference(uri, reference.GetAttribute("Type"), transforms, digestMethod, digest));
        }

        if (references.Count == 0)
        {
            return null;
        }

        var properties = Descendants(element, "SignedProperties").FirstOrDefault();
        var certificate = properties is null ? null : CertificateDigest(properties, budget);
        var time = properties is null ? null : Descendants(properties, "SigningTime").FirstOrDefault()?.InnerText.Trim();
        DateTimeOffset? signingTime = DateTimeOffset.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed) ? parsed : null;

        var carried = new List<X509Certificate2>();
        var keyInfo = Child(element, "KeyInfo", Ds);
        List<XmlElement> texts = [.. (keyInfo is null ? [] : keyInfo.GetElementsByTagName("X509Certificate", Ds).OfType<XmlElement>()).Concat(Descendants(element, "EncapsulatedX509Certificate"))];
        XadesBudget.AtMost(texts.Count, budget.Limits.MaxCertificates, "certificates");
        foreach (var text in texts)
        {
            budget.Step();
            if (Base64(text.InnerText, budget) is not { } raw)
            {
                return null;
            }

            try
            {
                carried.Add(X509CertificateLoader.LoadCertificate(raw));
            }
            catch (CryptographicException)
            {
                return null;
            }
        }

        var signer = SignerAmong(carried, certificate, budget);
        return new XadesSignature(document, element, index, signedInfo, canonicalization, method, references, value, properties, certificate)
        {
            Signer = signer,
            Carried = [.. carried.Where(c => signer is null || !c.RawDataMemory.Span.SequenceEqual(signer.RawDataMemory.Span))],
            SigningTime = signingTime,
        };
    }

    /// <summary>
    /// Finds every certificate an element carries, wherever the signatures in it keep one: the key information, the
    /// certificate values, and inside the time-stamps, OCSP answers and whatever else the XAdES properties encapsulate
    /// (audit SIG-04; <see cref="CarriedCertificates"/>).
    /// </summary>
    /// <param name="scope">The element.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The encodings of the certificates, or <see langword="null"/> when one of these values cannot be read.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public static IReadOnlyList<byte[]>? CertificatesWithin(XmlElement scope, XadesBudget budget)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(budget);
        var found = new List<byte[]>();
        foreach (var element in scope.GetElementsByTagName("*").OfType<XmlElement>())
        {
            budget.Step();
            var isCertificate = element is { LocalName: "X509Certificate", NamespaceURI: Ds };
            if (!isCertificate && !(element.LocalName.StartsWith("Encapsulated", StringComparison.Ordinal) && element.NamespaceURI.StartsWith(Xades, StringComparison.Ordinal)))
            {
                continue;
            }

            if (Base64(element.InnerText, budget) is not { } raw)
            {
                return null;
            }

            if (isCertificate || element.LocalName == "EncapsulatedX509Certificate")
            {
                found.Add(raw);
            }
            else if (CarriedCertificates.OfValue(raw) is { } inner)
            {
                found.AddRange(inner);
            }
            else
            {
                return null;
            }
        }

        return found;
    }

    /// <summary>
    /// Whether a signature holds no object nobody signed (review R3-D03): beside its <c>SignedInfo</c>, value and key
    /// information it has only objects (<c>ds:Object</c>), and each is one a reference of the signature points at, or
    /// holds the signature's XAdES properties and nothing else — the signed ones, which a reference points at, and the
    /// unsigned ones (a time-stamp, validation data). Asked of every signature of an ASiC container, where another
    /// object would travel under the signatures' name. What the references say of the elements is the signature's own
    /// check (<see cref="Bind"/>, <see cref="Cover"/>).
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="element">The <c>ds:Signature</c> element.</param>
    /// <returns>Whether it does.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public static bool CoversItsObjects(XadesDocument document, XmlElement element)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(element);
        var budget = document.Budget;
        var covered = new HashSet<XmlElement>();
        List<XmlElement> references = Child(element, "SignedInfo", Ds) is { } signedInfo ? Children(signedInfo, "Reference", Ds) : [];
        foreach (var reference in references)
        {
            budget.Step();
            if (document.Target(reference.GetAttribute("URI")) is { } target)
            {
                covered.Add(target);
            }
        }

        foreach (var node in element.ChildNodes.Cast<XmlNode>())
        {
            budget.Step();
            if (IsSpace(node))
            {
                continue;
            }

            if (node is not XmlElement { NamespaceURI: Ds } child || child.LocalName is not ("SignedInfo" or "SignatureValue" or "KeyInfo" or "Object"))
            {
                return false;
            }

            if (child.LocalName == "Object" && !covered.Contains(child) && !HoldsOnlyProperties(child, covered, budget))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Ties the signature's references to the signed files: every reference but those to its own signed properties and
    /// key information stands for one file — an outside URI for a file beside it (the only file, else the file of
    /// that name), a reference to an object of the signature for the file the object holds (its text, base64) — and
    /// every file is signed exactly once. A signature lies in one document, so at most one reference is to the document
    /// it lies in (enveloped).
    /// </summary>
    /// <param name="files">The signed files with their names (a name may be unknown when there is one file).</param>
    /// <returns>The binding, or <see langword="null"/> when the signature signs anything else.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public Binding? Bind(IReadOnlyList<(string? Name, byte[] Data)> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var used = new bool[files.Count];
        var outside = new List<(string Uri, byte[] Data)>();
        var data = new Dictionary<Reference, byte[]>();
        var enveloped = false;
        foreach (var reference in References)
        {
            Budget.Step();
            var target = reference.Uri is { } local && local.StartsWith('#') ? _document.Target(local) : null;
            if (IsSignedProperties(reference, target) || (target is not null && target == Child(Element, "KeyInfo", Ds)))
            {
                continue;
            }

            int file;
            if (reference.Uri is { Length: > 0 } uri && !uri.StartsWith('#'))
            {
                if (reference.Transforms.Count > 0)
                {
                    return null;
                }

                file = files.Count == 1 ? 0 : FileNamed(files, uri);
                if (file >= 0)
                {
                    outside.Add((uri, files[file].Data));
                    data[reference] = files[file].Data;
                }
            }
            else if (target is not null && target.ParentNode == Element && target.LocalName == "Object" && target.NamespaceURI == Ds && Held(target) is { } held)
            {
                file = -1;
                for (var i = 0; i < files.Count && file < 0; i++)
                {
                    Budget.Step();
                    if (!used[i] && files[i].Data.AsSpan().SequenceEqual(held))
                    {
                        file = i;
                    }
                }
            }
            else if (reference.Uri is "" && !enveloped && Enveloped(reference.Transforms) is { } signed)
            {
                // An enveloped signature signs the XML document it lies in: the file is that document as it was before
                // the signature went into it (the same canonical form). The digest is checked over those octets. Each
                // file is read as XML at most once (one such reference), within the check's budget.
                enveloped = true;
                file = -1;
                for (var i = 0; i < files.Count && file < 0; i++)
                {
                    if (!used[i]
                        && XadesDocument.Load(files[i].Data, Budget) is { Xml.DocumentElement: { } root } candidate
                        && CanonicalAfter(root, reference.Transforms, candidate) is { } own
                        && own.AsSpan().SequenceEqual(signed))
                    {
                        file = i;
                    }
                }

                if (file >= 0)
                {
                    data[reference] = signed;
                }
            }
            else
            {
                return null;
            }

            if (file < 0 || used[file])
            {
                return null;
            }

            used[file] = true;
        }

        return Array.TrueForAll(used, static u => u) ? new Binding(outside, data) : null;
    }

    /// <summary>
    /// Resolves what the signature covers, within the check's budget, as a verifier must before it computes a digest:
    /// the octets of every reference (an outside one and the enveloped one are the files of the binding, the others
    /// their element after the transforms the server understands), with a reference of the signed properties' type — or
    /// to any signed properties — standing for the signature's own signed properties and nothing else, one reference
    /// covering them, and the canonical <c>SignedInfo</c>. Every signature passes it before its value is verified: here
    /// (<see cref="VerifyHere"/>), and before a signature of the national algorithms goes to the provider's library
    /// (review R3-W05: the library canonicalizes and hashes whatever a reference names, and it has no budget; a
    /// reference of the signed properties' type to a huge element of the file reached it unmeasured). What the library
    /// then processes is what this pass already processed, within the budget.
    /// </summary>
    /// <param name="binding">What the outside references stand for.</param>
    /// <returns>What the references and <c>SignedInfo</c> cover; or <see langword="null"/> when a reference names
    /// nothing, the wrong element or a transform the server does not understand, or the signed properties are not
    /// covered.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public Coverage? Cover(Binding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        return Resolve(binding, null) is { } octets && Canonical(_signedInfo, _canonicalization, _document) is { } signedInfo ? new Coverage(octets, signedInfo) : null;
    }

    /// <summary>
    /// Verifies the signature here (SHA-2 with RSA or ECDSA): what it covers (<see cref="Cover"/>), the digest of every
    /// reference over its octets, that the signed properties name the signer's certificate by its digest, and the value
    /// over the canonical <c>SignedInfo</c>.
    /// </summary>
    /// <param name="binding">What the outside references stand for.</param>
    /// <returns>Whether the signature is valid.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public bool VerifyHere(Binding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        if (!Methods.TryGetValue(Method, out var method) || Signer is not { } signer
            || References.Any(static r => !Digests.ContainsKey(r.DigestMethod))
            || Cover(binding) is not { } coverage)
        {
            return false;
        }

        for (var i = 0; i < References.Count; i++)
        {
            Budget.Step();
            if (!CryptographicOperations.FixedTimeEquals(Hash(Digests[References[i].DigestMethod], coverage.Octets[i], Budget), References[i].Digest))
            {
                return false;
            }
        }

        if (_certificateDigest is not { } named
            || !Digests.TryGetValue(named.Method, out var certificateHash)
            || !CryptographicOperations.FixedTimeEquals(Hash(certificateHash, signer.RawData, Budget), named.Value))
        {
            return false;
        }

        var signed = coverage.SignedInfo;

        try
        {
            if (method.Ecdsa)
            {
                using var ecdsa = signer.GetECDsaPublicKey();
                return ecdsa is not null && SignatureAlgorithms.IsStrong(ecdsa) && ecdsa.VerifyData(signed, _value, method.Hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            }

            using var rsa = signer.GetRSAPublicKey();
            return rsa is not null && SignatureAlgorithms.IsStrong(rsa) && rsa.VerifyData(signed, _value, method.Hash, RSASignaturePadding.Pkcs1);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>
    /// Reads the signature time-stamp (<c>xades:SignatureTimeStamp</c>: an RFC 3161 token over the canonical
    /// <c>ds:SignatureValue</c> element) when .NET can verify it: the token's own signature and that it stamps this
    /// signature's value. A token of the national algorithms is left out here: <see cref="NationalStampHere"/> hands it
    /// to the provider's library (review L12).
    /// </summary>
    /// <returns>The time-stamp, whose authority is judged apart; or <see langword="null"/>.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public TimeStamp? StampHere() => StampParts() is { } parts ? TimeStampTokens.Verify(parts.Token, parts.Covered) : null;

    /// <summary>
    /// The signature time-stamp of the national algorithms (ДСТУ 4145 with ГОСТ 34.311 or ДСТУ 7564), which .NET cannot
    /// verify, with the bytes it must stamp (the canonical <c>ds:SignatureValue</c> element): the provider's library
    /// verifies it (review L12).
    /// </summary>
    /// <returns>The token and the bytes it stamps; or <see langword="null"/> when there is no such token.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public (byte[] Token, byte[] Covered)? NationalStampHere() =>
        StampParts() is { } parts && TimeStampTokens.IsNational(parts.Token) == true ? parts : null;

    /// <summary>
    /// The signature time-stamp of SHA-2 that carries no certificate of its service (review R3-D02: the provider's library
    /// does not ask the service for it), with the bytes it must stamp (the canonical <c>ds:SignatureValue</c> element): it
    /// is verified once the trust list is at hand, where its certificate is looked for.
    /// </summary>
    /// <returns>The token and the bytes it stamps; or <see langword="null"/> when there is no such token.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public (byte[] Token, byte[] Covered)? BareStampHere() =>
        StampParts() is { } parts && TimeStampTokens.IsBare(parts.Token) ? parts : null;

    /// <summary>
    /// Reads the validation data of the signature: its certificate and revocation values, which stand among its unsigned
    /// properties. Its archive time-stamps are read apart (<see cref="ArchiveStamps"/>).
    /// </summary>
    /// <returns>The data.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public ValidationData Validation()
    {
        if (Descendants(Element, "UnsignedSignatureProperties").FirstOrDefault() is not { } unsigned)
        {
            return new ValidationData();
        }

        List<XmlElement> properties = [.. unsigned.ChildNodes.OfType<XmlElement>().Where(static e => e.NamespaceURI.StartsWith(Xades, StringComparison.Ordinal))];
        return new ValidationData
        {
            HasCertificates = properties.Exists(static p => p.LocalName == "CertificateValues" && Descendants(p, "EncapsulatedX509Certificate").Any()),
            Revocation = Decoded(properties, "RevocationValues", "EncapsulatedOCSPValue", "EncapsulatedCRLValue"),
        };
    }

    /// <summary>
    /// Whether an object of a signature holds the signature's XAdES properties and nothing else: one
    /// <c>QualifyingProperties</c> element with the signed properties a reference points at and, at most, the unsigned ones.
    /// </summary>
    /// <param name="holder">The object.</param>
    /// <param name="covered">The elements the references of the signature point at.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>Whether it does.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    private static bool HoldsOnlyProperties(XmlElement holder, HashSet<XmlElement> covered, XadesBudget budget)
    {
        XmlElement? properties = null;
        foreach (var node in holder.ChildNodes.Cast<XmlNode>())
        {
            budget.Step();
            if (IsSpace(node))
            {
                continue;
            }

            if (properties is not null || node is not XmlElement { LocalName: "QualifyingProperties" } only || !only.NamespaceURI.StartsWith(Xades, StringComparison.Ordinal))
            {
                return false;
            }

            properties = only;
        }

        if (properties is null)
        {
            return false;
        }

        var signed = false;
        foreach (var node in properties.ChildNodes.Cast<XmlNode>())
        {
            budget.Step();
            if (IsSpace(node))
            {
                continue;
            }

            if (node is not XmlElement child || !child.NamespaceURI.StartsWith(Xades, StringComparison.Ordinal))
            {
                return false;
            }

            if (child.LocalName == "SignedProperties" && covered.Contains(child))
            {
                signed = true;
            }
            else if (child.LocalName != "UnsignedProperties")
            {
                return false;
            }
        }

        return signed;
    }

    /// <summary>
    /// Whether a node is white space between elements.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsSpace(XmlNode node) => node is XmlWhitespace or XmlSignificantWhitespace;

    /// <summary>
    /// The first child element of a name.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="name">The local name.</param>
    /// <param name="ns">The namespace.</param>
    /// <returns>The element, or <see langword="null"/>.</returns>
    private static XmlElement? Child(XmlElement parent, string name, string ns) => Children(parent, name, ns).FirstOrDefault();

    /// <summary>
    /// The child elements of a name.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="name">The local name.</param>
    /// <param name="ns">The namespace.</param>
    /// <returns>The elements.</returns>
    private static List<XmlElement> Children(XmlElement parent, string name, string ns)
        => [.. parent.ChildNodes.OfType<XmlElement>().Where(e => e.LocalName == name && e.NamespaceURI == ns)];

    /// <summary>
    /// The descendant elements of a XAdES name (any version of the namespace).
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="name">The local name.</param>
    /// <returns>The elements in document order.</returns>
    private static IEnumerable<XmlElement> Descendants(XmlElement parent, string name)
        => parent.GetElementsByTagName(name, "*").OfType<XmlElement>().Where(static e => e.NamespaceURI.StartsWith(Xades, StringComparison.Ordinal));

    /// <summary>
    /// The digest of the signing certificate the signed properties name (<c>SigningCertificateV2</c> or
    /// <c>SigningCertificate</c>: the first certificate's <c>CertDigest</c>).
    /// </summary>
    /// <param name="properties">The signed properties.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The algorithm and the digest, or <see langword="null"/>.</returns>
    private static (string Method, byte[] Value)? CertificateDigest(XmlElement properties, XadesBudget budget)
    {
        var digest = Descendants(properties, "CertDigest").FirstOrDefault();
        var method = digest is null ? null : Child(digest, "DigestMethod", Ds)?.GetAttribute("Algorithm");
        var value = digest is null ? null : Base64(Child(digest, "DigestValue", Ds)?.InnerText, budget);
        return method is { Length: > 0 } && value is not null ? (method, value) : null;
    }

    /// <summary>
    /// Finds the signer's certificate among those a signature carries: the one the signed properties name by a SHA-2
    /// digest, else the only end-entity certificate.
    /// </summary>
    /// <param name="carried">The certificates.</param>
    /// <param name="named">The digest the signed properties name.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The certificate, or <see langword="null"/>.</returns>
    private static X509Certificate2? SignerAmong(List<X509Certificate2> carried, (string Method, byte[] Value)? named, XadesBudget budget)
    {
        if (named is { } digest && Digests.TryGetValue(digest.Method, out var hash))
        {
            return carried.FirstOrDefault(c => CryptographicOperations.FixedTimeEquals(Hash(hash, c.RawData, budget), digest.Value));
        }

        var endEntities = carried.Where(static c => c.Extensions.OfType<X509BasicConstraintsExtension>().FirstOrDefault() is not { CertificateAuthority: true })
            .DistinctBy(static c => Convert.ToHexString(c.RawData))
            .ToList();
        return endEntities is [var only] ? only : null;
    }

    /// <summary>
    /// Whether a reference covers the signed properties.
    /// </summary>
    /// <param name="reference">The reference.</param>
    /// <param name="target">The element it points at, if any.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsSignedProperties(Reference reference, XmlElement? target)
        => string.Equals(reference.Type, SignedPropertiesType, StringComparison.Ordinal)
            || (target is not null && target.LocalName == "SignedProperties" && target.NamespaceURI.StartsWith(Xades, StringComparison.Ordinal));

    /// <summary>
    /// The file an outside URI names.
    /// </summary>
    /// <param name="files">The signed files.</param>
    /// <param name="uri">The URI.</param>
    /// <returns>The index of the file, or -1.</returns>
    private static int FileNamed(IReadOnlyList<(string? Name, byte[] Data)> files, string uri)
    {
        string name;
        try
        {
            name = Uri.UnescapeDataString(uri);
        }
        catch (UriFormatException)
        {
            return -1;
        }

        for (var i = 0; i < files.Count; i++)
        {
            if (string.Equals(files[i].Name, name, StringComparison.Ordinal) || string.Equals(files[i].Name, uri, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Canonicalizes a document's root element as the transforms after an enveloped one say.
    /// </summary>
    /// <param name="root">The root element.</param>
    /// <param name="transforms">The reference's transforms (the enveloped one first).</param>
    /// <param name="context">The file the element was read from (its budget, its <c>xml:</c> attributes).</param>
    /// <returns>The octets, or <see langword="null"/> for transforms not understood.</returns>
    private static byte[]? CanonicalAfter(XmlElement root, IReadOnlyList<XmlElement> transforms, XadesDocument context) => transforms switch
    {
        [_] => Canonical(root, C14N, null, context),
        [_, var method] => Canonical(root, method, context),
        _ => null,
    };

    /// <summary>
    /// Canonicalizes an element by a canonicalization method element (its algorithm and, for the exclusive one, its list
    /// of inclusive prefixes).
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="method">The method element.</param>
    /// <param name="context">The file the element was read from.</param>
    /// <returns>The octets, or <see langword="null"/> for an algorithm not understood.</returns>
    private static byte[]? Canonical(XmlElement element, XmlElement method, XadesDocument context)
    {
        var prefixes = method.GetElementsByTagName("InclusiveNamespaces", ExclusiveC14N).OfType<XmlElement>().FirstOrDefault()?.GetAttribute("PrefixList");
        return Canonical(element, method.GetAttribute("Algorithm"), prefixes, context);
    }

    /// <summary>
    /// Canonicalizes an element as a subset of its document: the element with the namespaces it inherits from its
    /// ancestors (canonical XML renders them on the apex; the exclusive form only those it uses). The octets count
    /// against the check's budget.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="algorithm">The canonicalization.</param>
    /// <param name="prefixes">The inclusive prefixes of the exclusive canonicalization.</param>
    /// <param name="context">The file the element was read from (or a copy of it): its budget and whether it has
    /// <c>xml:</c> attributes.</param>
    /// <returns>The octets, or <see langword="null"/> for an algorithm not understood or a document with <c>xml:</c>
    /// attributes (which the canonical forms treat differently).</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    private static byte[]? Canonical(XmlElement element, string algorithm, string? prefixes, XadesDocument context)
    {
        if (!Canonicalizations.TryGetValue(algorithm, out var form) || context.UsesXmlAttributes)
        {
            return null;
        }

        context.Budget.Step();
        var subset = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        var copy = (XmlElement)subset.ImportNode(element, deep: true);
        for (var ancestor = element.ParentNode as XmlElement; ancestor is not null; ancestor = ancestor.ParentNode as XmlElement)
        {
            foreach (var declaration in ancestor.Attributes.OfType<XmlAttribute>().Where(static a => a.NamespaceURI == XmlnsNamespace))
            {
                if (!copy.HasAttribute(declaration.Name))
                {
                    copy.SetAttributeNode((XmlAttribute)subset.ImportNode(declaration, deep: true));
                }
            }
        }

        subset.AppendChild(copy);
        Transform transform = form.Exclusive
            ? new XmlDsigExcC14NTransform(form.Comments, string.IsNullOrWhiteSpace(prefixes) ? null : prefixes)
            : new XmlDsigC14NTransform(form.Comments);
        transform.LoadInput(subset);
        using var output = (Stream)transform.GetOutput(typeof(Stream));
        using var bytes = new MemoryStream();

        // Counted chunk by chunk: a form beyond the budget is refused before it is copied whole.
        var chunk = new byte[64 * 1024];
        int read;
        while ((read = output.Read(chunk)) > 0)
        {
            context.Budget.Processed(read);
            bytes.Write(chunk, 0, read);
        }

        return bytes.ToArray();
    }

    /// <summary>
    /// Hashes data, counted against the check's budget.
    /// </summary>
    /// <param name="hash">The algorithm.</param>
    /// <param name="data">The data.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The digest.</returns>
    /// <exception cref="XadesLimitException">The check processed too many bytes or outlived its deadline.</exception>
    private static byte[] Hash(HashAlgorithmName hash, byte[] data, XadesBudget budget)
    {
        budget.Processed(data.Length);
        return hash == HashAlgorithmName.SHA512 ? SHA512.HashData(data) : hash == HashAlgorithmName.SHA384 ? SHA384.HashData(data) : SHA256.HashData(data);
    }

    /// <summary>
    /// Decodes base64 text (with any white space), its characters counted against the check's budget before the work.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The bytes, or <see langword="null"/>.</returns>
    /// <exception cref="XadesLimitException">The check processed too many bytes or outlived its deadline.</exception>
    private static byte[]? Base64(string? text, XadesBudget budget)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        // The decoder skips the white space XML writes between the lines (space, tab, line breaks) itself.
        budget.Processed(text.Length);
        try
        {
            return Convert.FromBase64String(text);
        }
        catch (FormatException)
        {
            // Other white space (rare): taken out first, as before.
        }

        budget.Processed(text.Length);
        try
        {
            return Convert.FromBase64String(string.Concat(text.Where(static c => !char.IsWhiteSpace(c))));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Decodes the values some of the unsigned properties hold.
    /// </summary>
    /// <param name="properties">The unsigned properties.</param>
    /// <param name="property">The property that holds them.</param>
    /// <param name="values">The names of the values.</param>
    /// <returns>The bytes of each value that is base64.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    private List<byte[]> Decoded(List<XmlElement> properties, string property, params string[] values)
        => properties.Where(p => p.LocalName == property)
            .SelectMany(p => values.SelectMany(v => Descendants(p, v)))
            .Select(e => Base64(e.InnerText, Budget))
            .OfType<byte[]>()
            .ToList();

    /// <summary>
    /// The token of the signature time-stamp and the bytes it stamps: the canonical <c>ds:SignatureValue</c> element.
    /// </summary>
    /// <returns>The token and the bytes; or <see langword="null"/> when the signature has no readable time-stamp.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    private (byte[] Token, byte[] Covered)? StampParts()
    {
        if (Descendants(Element, "SignatureTimeStamp").FirstOrDefault() is not { } stamp
            || Child(Element, "SignatureValue", Ds) is not { } value
            || Base64(Descendants(stamp, "EncapsulatedTimeStamp").FirstOrDefault()?.InnerText, Budget) is not { } token)
        {
            return null;
        }

        return CanonicalBy(value, Child(stamp, "CanonicalizationMethod", Ds)) is { } covered ? (token, covered) : null;
    }

    /// <summary>
    /// The bytes the text of an object of the signature decodes to, decoded once for the check (review R3-V02).
    /// </summary>
    /// <param name="target">The object.</param>
    /// <returns>The bytes, or <see langword="null"/> when its text is no base64.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    private byte[]? Held(XmlElement target)
    {
        if (!_held.TryGetValue(target, out var held))
        {
            _held[target] = held = Base64(target.InnerText, Budget);
        }

        return held;
    }

    /// <summary>
    /// Canonicalizes an element of the file by a method, or by canonical XML 1.0 when none is named.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="method">The method element, or <see langword="null"/>.</param>
    /// <returns>The octets, or <see langword="null"/> for an algorithm not understood.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    private byte[]? CanonicalBy(XmlElement element, XmlElement? method)
        => method is null ? Canonical(element, C14N, null, _document) : Canonical(element, method, _document);

    /// <summary>
    /// The octets of every reference, in order: an outside one and the enveloped one are the files of the binding, the others
    /// their element after its transforms. A reference whose transforms leave elements and not octets is canonicalized: by
    /// canonical XML 1.0 for its digest (XML-DSig), by the method an archive time-stamp names for that time-stamp.
    /// </summary>
    /// <param name="binding">What the outside references stand for.</param>
    /// <param name="nodesBy">The canonicalization of an archive time-stamp, or <see langword="null"/> for canonical XML 1.0.</param>
    /// <returns>The octets, or <see langword="null"/> as <see cref="Cover"/> says.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    private List<byte[]>? Resolve(Binding binding, XmlElement? nodesBy)
    {
        if (_signedProperties is null)
        {
            return null;
        }

        var octets = new List<byte[]>(References.Count);
        var propertiesCovered = false;
        foreach (var reference in References)
        {
            Budget.Step();
            byte[]? covered;
            if (binding.Data.TryGetValue(reference, out var file))
            {
                covered = nodesBy is not null && reference is { Uri: "", Transforms.Count: 1 } ? Enveloped(reference.Transforms, nodesBy) : file;
            }
            else if (reference.Uri is { } uri && uri.StartsWith('#') && _document.Target(uri) is { } target)
            {
                // A reference of the signed properties' type stands for them and nothing else: one pointing elsewhere fails
                // the signature before its element is processed (review R3-V02, R3-W05).
                if (IsSignedProperties(reference, target) && target != _signedProperties)
                {
                    return null;
                }

                covered = Octets(target, reference.Transforms, nodesBy);
                propertiesCovered |= target == _signedProperties;
            }
            else
            {
                return null;
            }

            if (covered is null)
            {
                return null;
            }

            octets.Add(covered);
        }

        return propertiesCovered ? octets : null;
    }

    /// <summary>
    /// The octets a reference to an element covers: its text decoded (the base64 transform; an object of the signature
    /// is decoded once for the check), else the element canonicalized (by its one canonicalization transform, else
    /// by the method given, else canonical XML 1.0).
    /// </summary>
    /// <param name="target">The element.</param>
    /// <param name="transforms">The reference's transforms.</param>
    /// <param name="nodesBy">The canonicalization of an element no transform made octets of, or <see langword="null"/>.</param>
    /// <returns>The octets, or <see langword="null"/> for transforms not understood.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    private byte[]? Octets(XmlElement target, IReadOnlyList<XmlElement> transforms, XmlElement? nodesBy) => transforms switch
    {
        [] => CanonicalBy(target, nodesBy),
        [var only] when only.GetAttribute("Algorithm") == Base64Transform => target.ParentNode == Element ? Held(target) : Base64(target.InnerText, Budget),
        [var only] => Canonical(target, only, _document),
        _ => null,
    };

    /// <summary>
    /// The octets a reference of an enveloped signature to its own document covers: the document without this
    /// signature, canonicalized as the transforms after the enveloped one say (canonical XML 1.0 when none does).
    /// </summary>
    /// <param name="transforms">The reference's transforms.</param>
    /// <param name="nodesBy">The canonicalization to use instead of the one the transforms say, or <see langword="null"/>.</param>
    /// <returns>The octets, or <see langword="null"/> when the transforms are not those of an enveloped signature, or
    /// the signature is the document itself.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    private byte[]? Enveloped(IReadOnlyList<XmlElement> transforms, XmlElement? nodesBy = null)
    {
        var document = _document.Xml;
        if (transforms is not [var first, ..] || first.GetAttribute("Algorithm") != EnvelopedTransform
            || document.DocumentElement is not { } root || root == Element)
        {
            return null;
        }

        // The copy is the file's own (read within the budget); it has the xml: attributes the file has.
        var position = _document.Signatures.ToList().IndexOf(Element);
        var copy = (XmlDocument)document.CloneNode(deep: true);
        var same = copy.GetElementsByTagName("Signature", Ds).OfType<XmlElement>().ElementAt(position);
        same.ParentNode!.RemoveChild(same);
        return nodesBy is null ? CanonicalAfter(copy.DocumentElement!, transforms, _document) : Canonical(copy.DocumentElement!, nodesBy, _document);
    }

    /// <summary>
    /// A reference of <c>SignedInfo</c>.
    /// </summary>
    /// <param name="Uri">Its URI, or <see langword="null"/> when it has none.</param>
    /// <param name="Type">Its type.</param>
    /// <param name="Transforms">Its transforms.</param>
    /// <param name="DigestMethod">Its digest algorithm.</param>
    /// <param name="Digest">Its digest.</param>
    internal sealed record Reference(string? Uri, string Type, IReadOnlyList<XmlElement> Transforms, string DigestMethod, byte[] Digest);

    /// <summary>
    /// What a signature covers (<see cref="Cover"/>).
    /// </summary>
    /// <param name="Octets">The octets of each reference, in the order of <see cref="References"/>.</param>
    /// <param name="SignedInfo">The canonical <c>SignedInfo</c>, which the value signs.</param>
    internal sealed record Coverage(IReadOnlyList<byte[]> Octets, byte[] SignedInfo);

    /// <summary>
    /// What the signature's references to outside files stand for.
    /// </summary>
    /// <param name="Outside">The data of each outside reference by its URI as the signature writes it (for the
    /// provider's library).</param>
    /// <param name="Data">The data of each outside reference.</param>
    internal sealed record Binding(IReadOnlyList<(string Uri, byte[] Data)> Outside, IReadOnlyDictionary<Reference, byte[]> Data)
    {
        /// <summary>
        /// Whether every file referenced by a SHA-2 digest has that digest: a signature of other bytes is of another
        /// document, whoever verifies its value (a digest of the national algorithms is left to the library).
        /// </summary>
        /// <param name="budget">The budget of the check (the files hashed count against it).</param>
        /// <returns>Whether no file differs.</returns>
        /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
        public bool SignsTheFiles(XadesBudget budget)
        {
            ArgumentNullException.ThrowIfNull(budget);
            foreach (var (reference, file) in Data)
            {
                if (Digests.TryGetValue(reference.DigestMethod, out var hash) && !CryptographicOperations.FixedTimeEquals(Hash(hash, file, budget), reference.Digest))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
