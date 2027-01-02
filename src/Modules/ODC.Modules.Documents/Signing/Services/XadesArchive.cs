using System.Xml;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The archival form of a XAdES signature (ETSI EN 319 132-1 §5.5.2): an <c>xadesv141:ArchiveTimeStamp</c> as the last of its
/// unsigned properties, over the signature and everything before it. What it stamps is computed by
/// <see cref="XadesSignature.ArchiveInput"/>; the earlier form of the 1.3.2 namespace is another one and is not computed here.
/// </summary>
internal static class XadesArchive
{
    /// <summary>
    /// The XAdES 1.3.2 namespace.
    /// </summary>
#pragma warning disable S5332 // A namespace, not an address: nothing is loaded from it.
    public const string Namespace = "http://uri.etsi.org/01903/v1.3.2#";

    /// <summary>
    /// The XAdES 1.4.1 namespace: the archive time-stamp and the validation data of time-stamps.
    /// </summary>
    public const string ArchiveNamespace = "http://uri.etsi.org/01903/v1.4.1#";
#pragma warning restore S5332

    /// <summary>
    /// The canonicalization of the time-stamps made here (exclusive, without comments): it does not depend on the namespaces the
    /// elements around the signature declare.
    /// </summary>
    public const string Canonicalization = "http://www.w3.org/2001/10/xml-exc-c14n#";

    /// <summary>
    /// The name of the archive time-stamp.
    /// </summary>
    public const string Stamp = "ArchiveTimeStamp";

    /// <summary>
    /// The name of the validation data of time-stamps.
    /// </summary>
    public const string StampValidationData = "TimeStampValidationData";

    /// <summary>
    /// The most signatures of a file that is extended.
    /// </summary>
    public const int MaxSignatures = CadesArchive.MaxSigners;

    /// <summary>
    /// The most archive time-stamps of one signature.
    /// </summary>
    public const int MaxStamps = CadesArchive.MaxStamps;

    /// <summary>
    /// The canonicalization method a new time-stamp will name, before it stands in a file.
    /// </summary>
    /// <returns>The <c>ds:CanonicalizationMethod</c> element.</returns>
    public static XmlElement CanonicalizationMethod()
    {
        var document = new XmlDocument { XmlResolver = null };
        var method = document.CreateElement("ds", "CanonicalizationMethod", XadesSignature.Ds);
        method.SetAttribute("Algorithm", Canonicalization);
        return method;
    }
}
