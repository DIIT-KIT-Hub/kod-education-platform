using System.Text;
using System.Xml;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Compares the document's XMP metadata before and after an update (review R3-Q04): a signer's tool may write the
/// metadata stream again, but only to change what the document information may change (<c>/Producer</c>,
/// <c>/Creator</c>, the dates): the modification and metadata dates, the creation date, the creator tool, the producer
/// and the instance's identifier and history. Everything else — the title, the author, the subject, any other property —
/// must stay as it was, so the update cannot make a viewer show other properties than the signed version.
/// The XML is read as a stream of tokens (no DTD, no resolver, no recursion, every token counted by the budget).
/// <para>
/// The comparison is structural over the whole tree: every element and attribute outside those properties is compared,
/// at any depth, and a property that may change may hold nothing but a value — text, the RDF containers of a value
/// (<c>rdf:Seq</c>, <c>rdf:Bag</c>, <c>rdf:Alt</c>, <c>rdf:li</c>, <c>rdf:Description</c>) and the fields of a history
/// event (<c>stEvt:*</c>), with no attribute but a language, <c>rdf:parseType</c> and those fields (review R3-V05: a
/// title nested inside a date, as an element or as an attribute of an <c>rdf:Description</c>, was left out of the
/// comparison with the date, and viewers that look for <c>dc:title</c> anywhere showed it).
/// </para>
/// <para>
/// A property is one only where XMP writes properties (review R3-V05, the nested case): an element right inside an
/// <c>rdf:Description</c> of <c>rdf:RDF</c>, or an attribute of such an <c>rdf:Description</c>. The same name anywhere
/// else — inside the value of a property that may not change, say a date inside <c>dc:title</c> — is compared like any
/// element or attribute, so the whole value of an unchanging property stays as it was.
/// </para>
/// </summary>
internal static class PdfMetadata
{
    /// <summary>
    /// How deep the metadata's elements may nest (XMP nests a handful of levels).
    /// </summary>
    private const int MaxDepth = 64;

    /// <summary>
    /// The namespace of RDF.
    /// </summary>
    private const string Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";

    /// <summary>
    /// The namespace of the fields of a history event (<c>xmpMM:History</c>).
    /// </summary>
    private const string ResourceEvent = "http://ns.adobe.com/xap/1.0/sType/ResourceEvent#";

    /// <summary>
    /// The namespace of namespace declarations.
    /// </summary>
    private const string Xmlns = "http://www.w3.org/2000/xmlns/";

    /// <summary>
    /// The namespace of <c>xml:lang</c>.
    /// </summary>
    private const string Xml = "http://www.w3.org/XML/1998/namespace";

    /// <summary>
    /// The RDF elements a value may be written with.
    /// </summary>
    private static readonly HashSet<string> RdfContainers = new(StringComparer.Ordinal) { "Seq", "Bag", "Alt", "li", "Description" };

    /// <summary>
    /// The properties a signer may write again: namespace and local name.
    /// </summary>
    private static readonly HashSet<(string Namespace, string Name)> Changing =
    [
        ("http://ns.adobe.com/xap/1.0/", "ModifyDate"),
        ("http://ns.adobe.com/xap/1.0/", "MetadataDate"),
        ("http://ns.adobe.com/xap/1.0/", "CreateDate"),
        ("http://ns.adobe.com/xap/1.0/", "CreatorTool"),
        ("http://ns.adobe.com/pdf/1.3/", "Producer"),
        ("http://ns.adobe.com/xap/1.0/mm/", "InstanceID"),
        ("http://ns.adobe.com/xap/1.0/mm/", "History"),
    ];

    /// <summary>
    /// Tells whether the new metadata differs from the old only in the properties a signer may write again. Metadata
    /// that is no readable XML must stay byte for byte.
    /// </summary>
    /// <param name="was">The decoded metadata of the signed version.</param>
    /// <param name="now">The decoded metadata of the update.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>Whether only those properties changed.</returns>
    public static bool ChangesOnlyDates(byte[] was, byte[] now, PdfBudget budget)
    {
        ArgumentNullException.ThrowIfNull(was);
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(budget);
        if (was.AsSpan().SequenceEqual(now))
        {
            return true;
        }

        var before = Tokens(was, budget);
        var after = Tokens(now, budget);
        return before is not null && after is not null && before.SequenceEqual(after, StringComparer.Ordinal);
    }

    /// <summary>
    /// Reads the metadata as tokens: each element with its attributes (sorted, namespace declarations left out), each
    /// text that is not only white space, each end of an element; the properties a signer may change are left out
    /// whole, as elements and as attributes where they stand as properties (<see cref="IsPropertyOf"/>), once
    /// <see cref="SkipValue"/> found nothing but a value in them.
    /// </summary>
    /// <param name="xml">The decoded metadata.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The tokens, or <see langword="null"/> when it is no readable XML.</returns>
    private static List<string>? Tokens(byte[] xml, PdfBudget budget)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            MaxCharactersFromEntities = 0,
            MaxCharactersInDocument = xml.LongLength * 4,
        };

        var tokens = new List<string>();
        try
        {
            using var stream = new MemoryStream(xml, writable: false);
            using var reader = XmlReader.Create(stream, settings);
            var attributes = new List<string>();

            // The elements open around the reader, outermost first.
            var open = new List<(string Namespace, string Name)>();

            // Skip leaves the reader on the node after the property: that node is read next without moving on.
            var skipped = false;
            while (skipped || reader.Read())
            {
                skipped = false;
                budget.Step();
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element when IsPropertyOf(open) && Changing.Contains((reader.NamespaceURI, reader.LocalName)):
                        if (!SkipValue(reader, budget))
                        {
                            return null;
                        }

                        skipped = !reader.EOF;
                        break;
                    case XmlNodeType.Element:
                        if (reader.Depth >= MaxDepth)
                        {
                            return null;
                        }

                        // Changing attributes are properties only on an rdf:Description of rdf:RDF.
                        var described = reader.NamespaceURI == Rdf && reader.LocalName == "Description" && open is [.., (Rdf, "RDF")];
                        tokens.Add(ElementToken(reader, attributes, described, budget));
                        if (reader.IsEmptyElement)
                        {
                            tokens.Add(">");
                        }
                        else
                        {
                            open.Add((reader.NamespaceURI, reader.LocalName));
                        }

                        break;
                    case XmlNodeType.EndElement:
                        open.RemoveAt(open.Count - 1);
                        tokens.Add(">");
                        break;
                    case XmlNodeType.Text or XmlNodeType.CDATA:
                        budget.Bytes(reader.Value.Length);
                        tokens.Add("#" + reader.Value);
                        break;
                }

                if (tokens.Count > budget.Limits.MaxContainerItems)
                {
                    return null;
                }
            }
        }
        catch (XmlException)
        {
            return null;
        }

        return tokens;
    }

    /// <summary>
    /// Tells whether an element opened inside these elements is a property of the metadata: right inside an
    /// <c>rdf:Description</c> of <c>rdf:RDF</c> (review R3-V05).
    /// </summary>
    /// <param name="open">The elements open around it, outermost first.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsPropertyOf(List<(string Namespace, string Name)> open) => open is [.., (Rdf, "RDF"), (Rdf, "Description")];

    /// <summary>
    /// Moves past a property a signer may write again, checking that it holds nothing but a value (review R3-V05):
    /// text, the RDF containers of a value and the fields of a history event, with no other attribute than a language,
    /// <c>rdf:parseType</c> and those fields. Like <see cref="XmlReader.Skip"/>, it leaves the reader on the node after
    /// the property's end.
    /// </summary>
    /// <param name="reader">The reader, on the property's element.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>Whether the property holds only a value.</returns>
    private static bool SkipValue(XmlReader reader, PdfBudget budget)
    {
        var depth = reader.Depth;
        if (!HoldsOnlyValueAttributes(reader, budget))
        {
            return false;
        }

        if (reader.IsEmptyElement)
        {
            reader.Read();
            return true;
        }

        while (reader.Read())
        {
            budget.Step();
            switch (reader.NodeType)
            {
                case XmlNodeType.EndElement when reader.Depth == depth:
                    reader.Read();
                    return true;
                case XmlNodeType.Element:
                    var partOfValue = reader.NamespaceURI == ResourceEvent || (reader.NamespaceURI == Rdf && RdfContainers.Contains(reader.LocalName));
                    if (reader.Depth >= MaxDepth || !partOfValue || !HoldsOnlyValueAttributes(reader, budget))
                    {
                        return false;
                    }

                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA:
                    budget.Bytes(reader.Value.Length);
                    break;
            }
        }

        return false;
    }

    /// <summary>
    /// Tells whether the element the reader stands on has only the attributes of a value: namespace declarations, a
    /// language, <c>rdf:parseType</c> and the fields of a history event.
    /// </summary>
    /// <param name="reader">The reader, on an element.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>Whether it has.</returns>
    private static bool HoldsOnlyValueAttributes(XmlReader reader, PdfBudget budget)
    {
        var only = true;
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                budget.Bytes(reader.Value.Length);
                only &= reader.NamespaceURI is Xmlns or Xml or ResourceEvent || (reader.NamespaceURI == Rdf && reader.LocalName == "parseType");
            }
            while (reader.MoveToNextAttribute());
            reader.MoveToElement();
        }

        return only;
    }

    /// <summary>
    /// The token of the element the reader stands on: its name and its attributes but namespace declarations and, on an
    /// <c>rdf:Description</c> of <c>rdf:RDF</c>, the changing properties, sorted.
    /// </summary>
    /// <param name="reader">The reader, on an element.</param>
    /// <param name="attributes">A list to reuse.</param>
    /// <param name="described">Whether the element's attributes are properties (an <c>rdf:Description</c> of <c>rdf:RDF</c>).</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The token.</returns>
    private static string ElementToken(XmlReader reader, List<string> attributes, bool described, PdfBudget budget)
    {
        attributes.Clear();
        var name = $"<{{{reader.NamespaceURI}}}{reader.LocalName}";
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                budget.Bytes(reader.Value.Length);
                if (reader.NamespaceURI != Xmlns && !(described && Changing.Contains((reader.NamespaceURI, reader.LocalName))))
                {
                    attributes.Add($"{{{reader.NamespaceURI}}}{reader.LocalName}={reader.Value}");
                }
            }
            while (reader.MoveToNextAttribute());
            reader.MoveToElement();
        }

        attributes.Sort(StringComparer.Ordinal);
        var token = new StringBuilder(name);
        foreach (var attribute in attributes)
        {
            token.Append(' ').Append(attribute);
        }

        return token.ToString();
    }
}
