using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// An XML file read for the check of its signatures within the check's <see cref="XadesBudget"/> (review R3-Q03): no
/// document type definitions, entities or outside resources, at most <see cref="XadesBudget.MaxCharacters"/>
/// characters, and the nodes and nesting counted by a reader that builds nothing before the document is built. One pass
/// over the elements then indexes the identifiers a same-document reference may name — an identifier more than one
/// element carries names none of them (signature wrapping) — and notes whether the file uses <c>xml:</c> attributes.
/// <see cref="SignatureMarkups"/> gives the markup of each signature as the file writes it, for an appended container
/// that must keep every earlier signature whole (review R3-V03).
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
    /// UTF-8 that refuses bytes it cannot decode (two different byte sequences never become the same text).
    /// </summary>
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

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
    /// The markup of every XML signature (<c>ds:Signature</c>) of a file as the file writes it, in document order — the
    /// same order as <see cref="Signatures"/> —, each as the SHA-256 of its characters from its start tag's <c>&lt;</c> to
    /// its end tag's <c>&gt;</c> (review R3-V03). An appended container must keep every earlier signature whole (its
    /// value and its unsigned properties), and comparing these is comparing the bytes: the file is decoded strictly (UTF-8,
    /// or UTF-16 with a byte order mark), so two texts are equal only when their bytes are. Nothing is built or written out
    /// again (the earlier comparison of <see cref="XmlNode.OuterXml"/> strings re-serialized every signature, unbounded):
    /// the file is read once more by a reader within the budget — its nodes and nesting count, so do the characters
    /// hashed — and a signature's place comes from the reader's line and position.
    /// </summary>
    /// <param name="xml">The bytes of the file.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The hexadecimal SHA-256 of each signature's markup, or <see langword="null"/> when the file is no XML in
    /// those encodings.</returns>
    /// <exception cref="XadesLimitException">The file goes beyond a limit.</exception>
    public static List<string>? SignatureMarkups(byte[] xml, XadesBudget budget)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(budget);
        if (xml.Length > budget.MaxCharacters)
        {
            throw new XadesLimitException("The file is too large.");
        }

        if (Decoded(xml) is not { } text)
        {
            return null;
        }

        var lines = LineStarts(text, budget);
        var spans = new List<(int Start, int End)>();
        var open = new Stack<(int Index, int Depth)>();
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), Settings(budget));
            if (reader is not IXmlLineInfo position || !position.HasLineInfo())
            {
                return null;
            }

            while (reader.Read())
            {
                budget.Step();
                if (reader.Depth > budget.Limits.MaxDepth)
                {
                    throw new XadesLimitException("The elements nest too deep.");
                }

                budget.Nodes(1 + reader.AttributeCount);
                if (reader.LocalName != "Signature" || reader.NamespaceURI != Ds
                    || reader.NodeType is not (XmlNodeType.Element or XmlNodeType.EndElement))
                {
                    continue;
                }

                // The reader places an element at the first character of its name, in the start and in the end tag.
                var name = Offset(lines, position.LineNumber, position.LinePosition);
                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (name < 1 || name > text.Length || text[name - 1] != '<')
                    {
                        return null;
                    }

                    spans.Add((name - 1, reader.IsEmptyElement ? TagEnd(text, name) : -1));
                    if (!reader.IsEmptyElement)
                    {
                        open.Push((spans.Count - 1, reader.Depth));
                    }
                }
                else if (open.TryPeek(out var top) && top.Depth == reader.Depth)
                {
                    open.Pop();
                    if (name < 2 || name > text.Length || text[name - 2] != '<' || text[name - 1] != '/')
                    {
                        return null;
                    }

                    spans[top.Index] = (spans[top.Index].Start, TagEnd(text, name));
                }
            }
        }
        catch (XmlException)
        {
            return null;
        }

        var markups = new List<string>(spans.Count);
        foreach (var (start, end) in spans)
        {
            if (end <= start)
            {
                return null;
            }

            budget.Processed((end - start) * (long)sizeof(char));
            markups.Add(Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(text.AsSpan(start, end - start)))));
        }

        return markups;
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
    /// Decodes a file strictly: UTF-8 (with or without its byte order mark), UTF-16 only with one.
    /// </summary>
    /// <param name="xml">The bytes.</param>
    /// <returns>The text, or <see langword="null"/> for bytes that are no text of those encodings.</returns>
    private static string? Decoded(byte[] xml)
    {
        Encoding encoding = StrictUtf8;
        var skip = 0;
        if (xml is [0xEF, 0xBB, 0xBF, ..])
        {
            skip = 3;
        }
        else if (xml is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..])
        {
            encoding = new UnicodeEncoding(bigEndian: xml[0] == 0xFE, byteOrderMark: false, throwOnInvalidBytes: true);
            skip = 2;
        }

        try
        {
            return encoding.GetString(xml, skip, xml.Length - skip);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>
    /// Where each line of a text begins, by the line breaks of XML (CR LF, CR, LF) as the reader counts them.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The offset of each line's first character.</returns>
    private static List<int> LineStarts(string text, XadesBudget budget)
    {
        var starts = new List<int> { 0 };
        var i = text.AsSpan().IndexOfAny('\r', '\n');
        while (i >= 0)
        {
            budget.Step();
            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                i++;
            }

            starts.Add(i + 1);
            var next = text.AsSpan(i + 1).IndexOfAny('\r', '\n');
            i = next < 0 ? -1 : i + 1 + next;
        }

        return starts;
    }

    /// <summary>
    /// The offset in the text of a line and position the reader reports (both counted from one).
    /// </summary>
    /// <param name="lines">Where each line begins.</param>
    /// <param name="line">The line.</param>
    /// <param name="column">The position in the line.</param>
    /// <returns>The offset, or -1 for a place the text does not have.</returns>
    private static int Offset(List<int> lines, int line, int column)
        => line >= 1 && line <= lines.Count && column >= 1 ? lines[line - 1] + column - 1 : -1;

    /// <summary>
    /// Where a tag ends: just past the first <c>&gt;</c> outside the quotes of its attribute values.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="from">An offset inside the tag (its name).</param>
    /// <returns>The offset after the tag, or -1 when it does not end.</returns>
    private static int TagEnd(string text, int from)
    {
        var quote = '\0';
        for (var i = from; i < text.Length; i++)
        {
            var c = text[i];
            if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == '>')
            {
                return i + 1;
            }
        }

        return -1;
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
