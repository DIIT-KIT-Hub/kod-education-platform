using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What an archival form puts into one XAdES signature (ETSI EN 319 132-1 §5.4, §5.5): certificate and revocation values where the
/// signature has none, the validation data of time-stamps for what comes beside values it has already, then an archive time-stamp.
/// It is always written the same way, with the namespaces declared on the elements themselves, so a text read back
/// (<see cref="Read"/>) is taken only when writing it again gives the very same text.
/// </summary>
internal sealed record XadesInsertion
{
    /// <summary>
    /// The start tag of the element around the unsigned properties.
    /// </summary>
    private const string UnsignedStart = $"<xades:UnsignedProperties xmlns:xades=\"{XadesArchive.Namespace}\">";

    /// <summary>
    /// The start tag of the element around the unsigned properties of the signature.
    /// </summary>
    private const string PropertiesStart = $"<xades:UnsignedSignatureProperties xmlns:xades=\"{XadesArchive.Namespace}\">";

    /// <summary>
    /// The element around a fragment while it is read.
    /// </summary>
    private const string Fragment = "fragment";

    /// <summary>
    /// The namespace of the values.
    /// </summary>
    private static readonly XNamespace Xades = XadesArchive.Namespace;

    /// <summary>
    /// The namespace of the archive time-stamp.
    /// </summary>
    private static readonly XNamespace Archive = XadesArchive.ArchiveNamespace;

    /// <summary>
    /// Gets the values of the signature.
    /// </summary>
    public XadesValues Values { get; init; } = XadesValues.None;

    /// <summary>
    /// Gets the validation data of time-stamps.
    /// </summary>
    public XadesValues StampData { get; init; } = XadesValues.None;

    /// <summary>
    /// Gets the token of the archive time-stamp, or <see langword="null"/> while there is none yet.
    /// </summary>
    public byte[]? Token { get; init; }

    /// <summary>
    /// Reads an insertion from the text of a file.
    /// </summary>
    /// <param name="text">The text inserted.</param>
    /// <param name="containers">How many of the elements around the properties it brings.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The insertion, or <see langword="null"/> when the text is anything but one as written here.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public static XadesInsertion? Read(string text, int containers, XadesBudget budget)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(budget);
        budget.Processed(2L * text.Length * sizeof(char));
        XElement? properties;
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = budget.MaxCharacters };
            using var reader = XmlReader.Create(new StringReader($"<{Fragment}>{text}</{Fragment}>"), settings);
            properties = XElement.Load(reader);
        }
        catch (XmlException)
        {
            return null;
        }

        if (containers == 2)
        {
            properties = properties.Element(Xades + "UnsignedProperties");
        }

        if (containers >= 1)
        {
            properties = properties?.Element(Xades + "UnsignedSignatureProperties");
        }

        if (properties is null || XadesValues.In(properties) is not { } values)
        {
            return null;
        }

        var stampData = properties.Element(Archive + XadesArchive.StampValidationData) is { } data ? XadesValues.In(data) : XadesValues.None;
        var token = properties.Element(Archive + XadesArchive.Stamp)?.Element(Xades + "EncapsulatedTimeStamp") is { } stamp ? XadesValues.Decoded(stamp) : null;
        if (stampData is null)
        {
            return null;
        }

        var read = new XadesInsertion { Values = values, StampData = stampData, Token = token };
        return read.Write(containers) == text ? read : null;
    }

    /// <summary>
    /// Writes the insertion.
    /// </summary>
    /// <param name="containers">How many of the elements around the properties the signature is missing.</param>
    /// <returns>The text: ASCII, without white space between the elements.</returns>
    public string Write(int containers)
    {
        var text = new StringBuilder();
        if (containers == 2)
        {
            text.Append(UnsignedStart);
        }

        if (containers >= 1)
        {
            text.Append(PropertiesStart);
        }

        Values.WriteTo(text);
        if (!StampData.IsEmpty)
        {
            text.Append("<xadesv141:TimeStampValidationData xmlns:xadesv141=\"" + XadesArchive.ArchiveNamespace + "\">");
            StampData.WriteTo(text);
            text.Append("</xadesv141:TimeStampValidationData>");
        }

        if (Token is not null)
        {
            text.Append("<xadesv141:ArchiveTimeStamp xmlns:xadesv141=\"" + XadesArchive.ArchiveNamespace + "\">")
                .Append("<ds:CanonicalizationMethod xmlns:ds=\"" + XadesSignature.Ds + "\" Algorithm=\"" + XadesArchive.Canonicalization + "\"/>")
                .Append("<xades:EncapsulatedTimeStamp xmlns:xades=\"" + XadesArchive.Namespace + "\">")
                .Append(Convert.ToBase64String(Token))
                .Append("</xades:EncapsulatedTimeStamp></xadesv141:ArchiveTimeStamp>");
        }

        if (containers >= 1)
        {
            text.Append("</xades:UnsignedSignatureProperties>");
        }

        if (containers == 2)
        {
            text.Append("</xades:UnsignedProperties>");
        }

        return text.ToString();
    }
}
