using System.Xml;

namespace ODC.Modules.Documents.Signing.Services;

/// <content>
/// The archive time-stamps of the signature (<c>xadesv141:ArchiveTimeStamp</c>, ETSI EN 319 132-1 §5.5.2) and the bytes they
/// stamp, computed from the file within the check's budget.
/// </content>
internal sealed partial class XadesSignature
{
    /// <summary>
    /// The time-stamps over the signature value, alone or with the references to the validation data: each proves that the signature
    /// existed at its time.
    /// </summary>
    private static readonly string[] SignatureStamps = ["SignatureTimeStamp", "SigAndRefsTimeStamp", "SigAndRefsTimeStampV2"];

    /// <summary>
    /// Gets the element that holds the signature's own signed properties (<c>xades:QualifyingProperties</c>), or
    /// <see langword="null"/>.
    /// </summary>
    public XmlElement? QualifyingProperties
        => _signedProperties?.ParentNode is XmlElement { LocalName: "QualifyingProperties", NamespaceURI: XadesArchive.Namespace } holder ? holder : null;

    /// <summary>
    /// Gets the unsigned properties (<c>xades:UnsignedProperties</c>), or <see langword="null"/>.
    /// </summary>
    public XmlElement? UnsignedProperties => QualifyingProperties is { } holder ? Child(holder, "UnsignedProperties", XadesArchive.Namespace) : null;

    /// <summary>
    /// Gets the unsigned properties of the signature itself (<c>xades:UnsignedSignatureProperties</c>), or <see langword="null"/>.
    /// </summary>
    public XmlElement? UnsignedSignatureProperties => UnsignedProperties is { } holder ? Child(holder, "UnsignedSignatureProperties", XadesArchive.Namespace) : null;

    /// <summary>
    /// Gets the archive time-stamps of the 1.4.1 namespace, the earliest first.
    /// </summary>
    public IReadOnlyList<XmlElement> ArchiveStamps => UnsignedSignatureProperties is { } holder ? Children(holder, XadesArchive.Stamp, XadesArchive.ArchiveNamespace) : [];

    /// <summary>
    /// Gets a value indicating whether the signature holds an archive time-stamp of an earlier namespace, which is computed by other
    /// rules.
    /// </summary>
    public bool HasOlderArchiveStamp
        => UnsignedSignatureProperties is { } holder && holder.ChildNodes.OfType<XmlElement>().Any(static e => e.LocalName == XadesArchive.Stamp && e.NamespaceURI != XadesArchive.ArchiveNamespace);

    /// <summary>
    /// Reads an archive time-stamp of the signature and computes what it must stamp.
    /// </summary>
    /// <param name="binding">What the outside references stand for.</param>
    /// <param name="stamp">One of <see cref="ArchiveStamps"/>.</param>
    /// <returns>The token and the bytes; or <see langword="null"/> when the element holds anything but one RFC 3161 token (an
    /// XML time-stamp, a list of what it includes) or names a canonicalization the server does not understand.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public XadesArchiveInput? ReadArchiveStamp(Binding binding, XmlElement stamp)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(stamp);
        var parts = stamp.ChildNodes.OfType<XmlElement>().ToList();
        var method = Child(stamp, "CanonicalizationMethod", Ds);
        var tokens = Children(stamp, "EncapsulatedTimeStamp", XadesArchive.Namespace);
        if (tokens is not [var only] || parts.Count != (method is null ? 1 : 2) || Base64(only.InnerText, Budget) is not { } token)
        {
            return null;
        }

        return ArchiveInput(binding, stamp, method) is { } covered ? new XadesArchiveInput(token, covered) : null;
    }

    /// <summary>
    /// The bytes an archive time-stamp stamps (ETSI EN 319 132-1 §5.5.2), one after another: what every reference of
    /// <c>ds:SignedInfo</c> covers, in order; <c>ds:SignedInfo</c>, <c>ds:SignatureValue</c> and, if there is one,
    /// <c>ds:KeyInfo</c>; the unsigned properties of the signature before the time-stamp, in order; every <c>ds:Object</c> but the
    /// one that holds the qualifying properties — also one a reference covers already. Each element is canonicalized by the
    /// method the time-stamp names, and so is what a reference covers when its transforms leave elements.
    /// </summary>
    /// <param name="binding">What the outside references stand for.</param>
    /// <param name="before">The time-stamp, or <see langword="null"/> for one that will stand after every unsigned property.</param>
    /// <param name="canonicalization">The method the time-stamp names, or <see langword="null"/> when it names none (canonical XML
    /// 1.0 then).</param>
    /// <returns>The bytes, or <see langword="null"/> when a part cannot be resolved or canonicalized.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public byte[]? ArchiveInput(Binding binding, XmlElement? before, XmlElement? canonicalization)
    {
        ArgumentNullException.ThrowIfNull(binding);
        if (QualifyingProperties is not { } holder || Child(Element, "SignatureValue", Ds) is not { } value || Resolve(binding, canonicalization) is not { } parts)
        {
            return null;
        }

        var elements = new List<XmlElement> { _signedInfo, value };
        elements.AddRange(Children(Element, "KeyInfo", Ds).Take(1));
        List<XmlElement> unsigned = UnsignedSignatureProperties is { } properties ? [.. properties.ChildNodes.OfType<XmlElement>()] : [];
        elements.AddRange(unsigned.TakeWhile(e => e != before));
        elements.AddRange(Children(Element, "Object", Ds).Where(o => o != holder.ParentNode));
        foreach (var element in elements)
        {
            if (CanonicalBy(element, canonicalization) is not { } octets)
            {
                return null;
            }

            parts.Add(octets);
        }

        var length = parts.Sum(static p => (long)p.Length);
        Budget.Processed(length);
        if (length > Array.MaxLength)
        {
            throw new XadesLimitException("The bytes of an archive time-stamp are too many.");
        }

        var input = new byte[length];
        var at = 0;
        foreach (var part in parts)
        {
            part.CopyTo(input, at);
            at += part.Length;
        }

        return input;
    }

    /// <summary>
    /// The tokens of the signature's time-stamps, without the archive ones.
    /// </summary>
    /// <returns>The tokens; an empty one where a value is no base64.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public IReadOnlyList<byte[]> SignatureStampTokens()
        => UnsignedSignatureProperties is { } holder
            ? TokensIn(holder.ChildNodes.OfType<XmlElement>().Where(static e => SignatureStamps.Contains(e.LocalName, StringComparer.Ordinal)))
            : [];

    /// <summary>
    /// The tokens of the archive time-stamps, the earliest first.
    /// </summary>
    /// <returns>The tokens; an empty one where a value is no base64.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public IReadOnlyList<byte[]> ArchiveStampTokens() => TokensIn(ArchiveStamps);

    /// <summary>
    /// Every OCSP answer and revocation list among the unsigned properties, those about time-stamps too.
    /// </summary>
    /// <returns>The values that are base64.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public IReadOnlyList<byte[]> RevocationData()
        => UnsignedSignatureProperties is { } holder
            ? [.. Descendants(holder, "EncapsulatedOCSPValue").Concat(Descendants(holder, "EncapsulatedCRLValue")).Select(e => Base64(e.InnerText, Budget)).OfType<byte[]>()]
            : [];

    /// <summary>
    /// Whether the signature has values of a kind among its unsigned properties.
    /// </summary>
    /// <param name="name"><c>CertificateValues</c> or <c>RevocationValues</c>.</param>
    /// <returns>Whether it has.</returns>
    public bool HoldsValues(string name) => UnsignedSignatureProperties is { } holder && Child(holder, name, XadesArchive.Namespace) is not null;

    /// <summary>
    /// The tokens some time-stamps hold.
    /// </summary>
    /// <param name="stamps">The time-stamps.</param>
    /// <returns>The tokens; an empty one where a value is no base64.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    private List<byte[]> TokensIn(IEnumerable<XmlElement> stamps)
        => [.. stamps.SelectMany(static s => Descendants(s, "EncapsulatedTimeStamp")).Select(e => Base64(e.InnerText, Budget) ?? [])];
}
