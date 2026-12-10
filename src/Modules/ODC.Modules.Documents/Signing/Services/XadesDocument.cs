using System.Xml;
using System.Xml.Linq;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// An XML file read for the check of its signatures within the check's <see cref="XadesBudget"/> (review R3-Q03): no
/// document type definitions, entities or outside resources, at most <see cref="XadesBudget.MaxCharacters"/>
/// characters, and the nodes and nesting counted by a reader that builds nothing before the document is built. One pass
/// over the elements then indexes the identifiers a same-document reference may name — an identifier more than one
/// element carries names none of them (signature wrapping) — and notes whether the file uses <c>xml:</c> attributes.
/// </summary>
internal sealed class XadesDocument
{
    /// <summary>
    /// The XML-DSig namespace.
    /// </summary>
    private const string Ds = "http://www.w3.org/2000/09/xmldsig#";

    /// <summary>
    /// The namespace of the <c>xml:</c> attributes.
    /// </summary>
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";

    /// <summary>
    /// The element of each identifier; <see langword="null"/> for one that several elements carry.
    /// </summary>
    private readonly Dictionary<string, XmlElement?> _identifiers;

    /// <summary>
    /// Initializes a new instance of the <see cref="XadesDocument"/> class.
    /// </summary>
    /// <param name="xml">The document.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <param name="identifiers">The element of each identifier.</param>
    /// <param name="usesXmlAttributes">Whether the document has <c>xml:</c> attributes.</param>
    private XadesDocument(XmlDocument xml, XadesBudget budget, Dictionary<string, XmlElement?> identifiers, bool usesXmlAttributes)
    {
        Xml = xml;
        Budget = budget;
        _identifiers = identifiers;
        UsesXmlAttributes = usesXmlAttributes;
        Signatures = [.. xml.GetElementsByTagName("Signature", Ds).OfType<XmlElement>()];
    }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public XmlDocument Xml { get; }

    /// <summary>
    /// Gets the budget of the check the document was read for.
    /// </summary>
    public XadesBudget Budget { get; }

    /// <summary>
    /// Gets the XML signatures of the document (<c>ds:Signature</c>) in document order.
    /// </summary>
    public IReadOnlyList<XmlElement> Signatures { get; }

    /// <summary>
    /// Gets a value indicating whether the document has attributes of the <c>xml:</c> namespace (<c>xml:base</c>,
    /// <c>xml:id</c>, <c>xml:lang</c>, <c>xml:space</c>), which the canonical forms inherit differently.
    /// </summary>
    public bool UsesXmlAttributes { get; }

    /// <summary>
    /// Reads an XML file within the budget, keeping the white space (it is signed).
    /// </summary>
    /// <param name="xml">The bytes.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The document, or <see langword="null"/> when it is no XML.</returns>
    /// <exception cref="XadesLimitException">The file goes beyond a limit.</exception>
    public static XadesDocument? Load(byte[] xml, XadesBudget budget)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(budget);
        if (!Scan(xml, budget))
        {
            return null;
        }

        XmlDocument document;
        try
        {
            document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
            using var reader = XmlReader.Create(new MemoryStream(xml, writable: false), Settings(budget));
            document.Load(reader);
        }
        catch (XmlException)
        {
            return null;
        }

        // One pass indexes every identifier (Id, ID, id) and notes the xml: attributes, so a reference is resolved
        // without walking the document again.
        var identifiers = new Dictionary<string, XmlElement?>(StringComparer.Ordinal);
        var usesXmlAttributes = false;
        foreach (var element in document.GetElementsByTagName("*").OfType<XmlElement>())
        {
            budget.Step();
            if (!element.HasAttributes)
            {
                continue;
            }

            foreach (var attribute in element.Attributes.OfType<XmlAttribute>())
            {
                usesXmlAttributes |= attribute.NamespaceURI == XmlNamespace;
            }

            foreach (var id in new[] { element.GetAttribute("Id"), element.GetAttribute("ID"), element.GetAttribute("id") }.Where(static v => v.Length > 0).Distinct(StringComparer.Ordinal))
            {
                identifiers[id] = identifiers.ContainsKey(id) ? null : element;
            }
        }

        return new XadesDocument(document, budget, identifiers, usesXmlAttributes);
    }

    /// <summary>
    /// Reads an XML file that is no signature (an ASiC manifest) within the budget.
    /// </summary>
    /// <param name="xml">The bytes.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The root element, or <see langword="null"/> when it is no XML.</returns>
    /// <exception cref="XadesLimitException">The file goes beyond a limit.</exception>
    public static XElement? LoadPlain(byte[] xml, XadesBudget budget)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(budget);
        if (!Scan(xml, budget))
        {
            return null;
        }

        try
        {
            using var reader = XmlReader.Create(new MemoryStream(xml, writable: false), Settings(budget));
            return XDocument.Load(reader).Root;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>
    /// The element a same-document reference (<c>#id</c>) points at: the one element of the document with that
    /// identifier (<c>Id</c>, <c>ID</c> or <c>id</c>); none when no element or several have it (signature wrapping).
    /// </summary>
    /// <param name="uri">The reference.</param>
    /// <returns>The element, or <see langword="null"/>.</returns>
    public XmlElement? Target(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        return uri.Length > 1 && uri[0] == '#' && _identifiers.TryGetValue(uri[1..], out var element) ? element : null;
    }

    /// <summary>
    /// Reads a file once without building anything: its size, its nodes and its nesting within the budget.
    /// </summary>
    /// <param name="xml">The bytes.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>Whether it is well-formed XML.</returns>
    /// <exception cref="XadesLimitException">The file goes beyond a limit.</exception>
    private static bool Scan(byte[] xml, XadesBudget budget)
    {
        // A character takes at least a byte: a file of no more bytes than characters allowed passes the size limit.
        if (xml.Length > budget.MaxCharacters)
        {
            throw new XadesLimitException("The file is too large.");
        }

        try
        {
            using var reader = XmlReader.Create(new MemoryStream(xml, writable: false), Settings(budget));
            while (reader.Read())
            {
                budget.Step();
                if (reader.Depth > budget.Limits.MaxDepth)
                {
                    throw new XadesLimitException("The elements nest too deep.");
                }

                budget.Nodes(1 + reader.AttributeCount);
            }

            return true;
        }
        catch (XmlException)
        {
            return false;
        }
    }

    /// <summary>
    /// The settings of every reader: no document type definitions (so no entities of its own) and no resolver, at most
    /// the characters of the budget (a zero would mean no limit, for the entities too).
    /// </summary>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The settings.</returns>
    private static XmlReaderSettings Settings(XadesBudget budget) => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersFromEntities = budget.MaxCharacters,
        MaxCharactersInDocument = budget.MaxCharacters,
        IgnoreWhitespace = false,
        IgnoreComments = false,
        IgnoreProcessingInstructions = false,
    };
}
