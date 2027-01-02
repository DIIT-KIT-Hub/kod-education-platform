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
/// <see cref="Inserted"/> tells which signatures a signatures file of an appended container gained over its previous
/// version, which it must keep whole — every earlier signature and all around it (review R3-V03).
/// </summary>
internal sealed partial class XadesDocument
{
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
        Signatures = [.. xml.GetElementsByTagName("Signature", XadesSignature.Ds).OfType<XmlElement>()];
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

            foreach (var id in IdentifiersOf(element))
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
    /// The signatures a signatures file of an ASiC container gained over its previous version (review R3-V03): the new
    /// file must be the previous one whole — every byte before and after the place of the insertion as it was — with
    /// signature elements (<c>ds:Signature</c>) inserted among the children of its root element, only white space
    /// around and between them. So nothing of the earlier signatures' context changes: not the root element, its
    /// attributes and the namespaces it declares (which an earlier signature inherits when it is canonicalized), not
    /// their order and not the text between them; comparing each earlier signature's markup alone left all of that free.
    /// (The IIT library appends a XAdES signature to a container in a signatures file of its own and leaves the earlier
    /// files as they are: those need no comparison at all.) The files are decoded strictly in the same encoding (UTF-8,
    /// or UTF-16 with a byte order mark: the same byte order mark), so equal texts are equal bytes; the new file is read
    /// once more by a reader within the budget (its nodes and nesting count, and so do the characters compared), and a
    /// signature's place comes from the reader's line and position, as the file writes it.
    /// </summary>
    /// <param name="was">The bytes of the previous version's file.</param>
    /// <param name="now">The bytes of the new file.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The indexes of the signatures inserted (nested ones too) among <see cref="Signatures"/> of the new file,
    /// in document order; or <see langword="null"/> when the new file is not the previous one with signatures inserted
    /// among its root's children, or either is no XML in those encodings.</returns>
    /// <exception cref="XadesLimitException">A file goes beyond a limit.</exception>
    public static IReadOnlyList<int>? Inserted(byte[] was, byte[] now, XadesBudget budget)
    {
        ArgumentNullException.ThrowIfNull(was);
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(budget);
        if (was.Length > budget.MaxCharacters || now.Length > budget.MaxCharacters)
        {
            throw new XadesLimitException("The file is too large.");
        }

        var preamble = PreambleLength(now);
        if (PreambleLength(was) != preamble || !was.AsSpan(0, preamble).SequenceEqual(now.AsSpan(0, preamble))
            || Decoded(was) is not { } before || Decoded(now) is not { } after
            || after.Length <= before.Length
            || Spans(after, budget) is not { } spans)
        {
            return null;
        }

        // The characters compared count toward the work of the check. Any place of removal from a to a + length gives
        // back the previous text exactly when a lies between its end's common part and its beginning's.
        budget.Processed(2L * after.Length * sizeof(char));
        var length = after.Length - before.Length;
        var highest = after.AsSpan().CommonPrefixLength(before);
        var lowest = Math.Max(0, before.Length - CommonSuffixLength(after, before));
        if (lowest > highest)
        {
            return null;
        }

        // The children of the root: the inserted text is white space, then one or more of them one after another with
        // only white space between, then white space.
        var children = spans.Select(static (span, index) => (span.Start, span.End, span.Depth, Index: index)).Where(static s => s.Depth == 1).ToList();
        for (var first = 0; first < children.Count; first++)
        {
            budget.Step();
            var start = children[first].Start;
            var from = Math.Max(lowest, start - SpaceBefore(after, start));
            var to = Math.Min(highest, start);
            if (from > to)
            {
                continue;
            }

            for (var last = first; last < children.Count; last++)
            {
                budget.Step();
                var end = children[last].End;
                if (end > to + length)
                {
                    break;
                }

                var space = SpaceAfter(after, end);
                if (end + space >= from + length)
                {
                    return [.. Enumerable.Range(children[first].Index, spans.Count - children[first].Index).TakeWhile(i => spans[i].Start < end)];
                }

                if (last + 1 < children.Count && children[last + 1].Start != end + space)
                {
                    break;
                }
            }
        }

        return null;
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
    /// Whether the document is a signatures file of an ASiC container that holds signatures and nothing else: at least one,
    /// each a child of the root element, with only white space around them. Any text, comment or element beside them would be
    /// signed by nobody (review R3-C02), and so would an object of a signature that none of its references covers
    /// (<see cref="XadesSignature.CoversItsObjects"/>, review R3-D03).
    /// </summary>
    /// <returns>Whether it is.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public bool HoldsOnlySignatures()
    {
        var signatures = 0;
        foreach (var node in Xml.ChildNodes.Cast<XmlNode>().Concat(Xml.DocumentElement!.ChildNodes.Cast<XmlNode>()))
        {
            Budget.Step();
            if (node is XmlElement { LocalName: "Signature", NamespaceURI: XadesSignature.Ds } signature && node.ParentNode == Xml.DocumentElement)
            {
                if (!XadesSignature.CoversItsObjects(this, signature))
                {
                    return false;
                }

                signatures++;
            }
            else if (node != Xml.DocumentElement && node is not (XmlDeclaration or XmlWhitespace or XmlSignificantWhitespace))
            {
                return false;
            }
        }

        return signatures > 0;
    }

    /// <summary>
    /// Whether every identifier an element and its descendants carry is theirs alone in the document. A signature
    /// inserted into the signatures file of an earlier one must not take an identifier the earlier one's references
    /// point at: the reference would then name nothing (signature wrapping), and the earlier signature would stop
    /// verifying in the newer container (review R3-V03).
    /// </summary>
    /// <param name="element">The element (a signature).</param>
    /// <returns>Whether no other element of the document carries one of its identifiers.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public bool OwnsIdentifiers(XmlElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        foreach (var each in element.GetElementsByTagName("*").OfType<XmlElement>().Prepend(element))
        {
            Budget.Step();
            foreach (var id in IdentifiersOf(each))
            {
                if (!_identifiers.TryGetValue(id, out var owner) || owner != each)
                {
                    return false;
                }
            }
        }

        return true;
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
    /// The identifiers an element carries (<c>Id</c>, <c>ID</c>, <c>id</c>), each once.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The identifiers.</returns>
    private static IEnumerable<string> IdentifiersOf(XmlElement element)
        => element.HasAttributes
            ? new[] { element.GetAttribute("Id"), element.GetAttribute("ID"), element.GetAttribute("id") }.Where(static v => v.Length > 0).Distinct(StringComparer.Ordinal)
            : [];

    /// <summary>
    /// The length of a file's byte order mark: three for UTF-8, two for UTF-16, else none.
    /// </summary>
    /// <param name="xml">The bytes.</param>
    /// <returns>The length.</returns>
    private static int PreambleLength(byte[] xml) => xml switch
    {
        [0xEF, 0xBB, 0xBF, ..] => 3,
        [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..] => 2,
        _ => 0,
    };

    /// <summary>
    /// Decodes a file strictly: UTF-8 (with or without its byte order mark), UTF-16 only with one.
    /// </summary>
    /// <param name="xml">The bytes.</param>
    /// <returns>The text, or <see langword="null"/> for bytes that are no text of those encodings.</returns>
    private static string? Decoded(byte[] xml)
    {
        var skip = PreambleLength(xml);
        Encoding encoding = skip == 2 ? new UnicodeEncoding(bigEndian: xml[0] == 0xFE, byteOrderMark: false, throwOnInvalidBytes: true) : StrictUtf8;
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
    /// The place of every XML signature (<c>ds:Signature</c>) of a text as the text writes it, in document order — the
    /// same order as <see cref="Signatures"/> —: from its start tag's <c>&lt;</c> to just past its end tag's
    /// <c>&gt;</c>, with its depth (the root element's children are at depth one). Nothing is built: a reader within the
    /// budget reads the text once — its nodes and nesting count — and a signature's place comes from the reader's line
    /// and position.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The places, or <see langword="null"/> when the text is no XML.</returns>
    /// <exception cref="XadesLimitException">The text goes beyond a limit.</exception>
    private static List<(int Start, int End, int Depth)>? Spans(string text, XadesBudget budget)
    {
        var lines = LineStarts(text, budget);
        var spans = new List<(int Start, int End, int Depth)>();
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
                if (reader.LocalName != "Signature" || reader.NamespaceURI != XadesSignature.Ds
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

                    spans.Add((name - 1, reader.IsEmptyElement ? TagEnd(text, name) : -1, reader.Depth));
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

                    spans[top.Index] = (spans[top.Index].Start, TagEnd(text, name), spans[top.Index].Depth);
                }
            }
        }
        catch (XmlException)
        {
            return null;
        }

        return spans.TrueForAll(static s => s.End > s.Start) ? spans : null;
    }

    /// <summary>
    /// How many characters two texts have in common at their ends.
    /// </summary>
    /// <param name="one">One text.</param>
    /// <param name="other">The other.</param>
    /// <returns>The length of their common end.</returns>
    private static int CommonSuffixLength(string one, string other)
    {
        var length = 0;
        while (length < one.Length && length < other.Length && one[one.Length - 1 - length] == other[other.Length - 1 - length])
        {
            length++;
        }

        return length;
    }

    /// <summary>
    /// How many characters of XML white space (space, tab, line breaks) come right before a place of a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="at">The place.</param>
    /// <returns>The count.</returns>
    private static int SpaceBefore(string text, int at)
    {
        var count = 0;
        while (at - count > 0 && text[at - count - 1] is ' ' or '\t' or '\r' or '\n')
        {
            count++;
        }

        return count;
    }

    /// <summary>
    /// How many characters of XML white space (space, tab, line breaks) come right after a place of a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="at">The place.</param>
    /// <returns>The count.</returns>
    private static int SpaceAfter(string text, int at)
    {
        var count = 0;
        while (at + count < text.Length && text[at + count] is ' ' or '\t' or '\r' or '\n')
        {
            count++;
        }

        return count;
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
