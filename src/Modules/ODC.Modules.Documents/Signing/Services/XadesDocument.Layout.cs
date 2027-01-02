using System.Text;
using System.Xml;

namespace ODC.Modules.Documents.Signing.Services;

/// <content>
/// The places of the unsigned properties in the text of a file, for the archival form, which goes into the file without another
/// byte of it being written again. The signing path does not use it: a new signature goes in by <see cref="Inserted"/>.
/// </content>
internal sealed partial class XadesDocument
{
    /// <summary>
    /// The elements that lead to the unsigned properties of a signature, from the outside in, with their namespaces; the elements
    /// inside the last one are the properties.
    /// </summary>
    private static readonly (string Name, string Namespace)[] PropertiesPath =
    [
        ("Signature", XadesSignature.Ds),
        ("Object", XadesSignature.Ds),
        ("QualifyingProperties", XadesArchive.Namespace),
        ("UnsignedProperties", XadesArchive.Namespace),
        ("UnsignedSignatureProperties", XadesArchive.Namespace),
    ];

    /// <summary>
    /// Finds where the unsigned properties of every signature stand in a file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The layout; or <see langword="null"/> when the file is no XML in UTF-8 or UTF-16, has no signature, or one of them
    /// lies inside another, has not exactly one element of qualifying properties, or writes the elements of its unsigned
    /// properties twice or as an empty tag.</returns>
    /// <exception cref="XadesLimitException">The file goes beyond a limit.</exception>
    public static XadesLayout? LayoutOf(byte[] file, XadesBudget budget)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(budget);
        if (file.Length > budget.MaxCharacters)
        {
            throw new XadesLimitException("The file is too large.");
        }

        if (Decoded(file) is not { } text || PlacesIn(text, budget) is not { Count: > 0 } found)
        {
            return null;
        }

        var signatures = new List<XadesSignaturePlaces>(found.Count);
        foreach (var signature in found)
        {
            if (signature.Children.SelectMany(static o => o.Children).ToList() is not [{ ContentEnd: >= 0 } qualifying]
                || qualifying.Children.Count > 1)
            {
                return null;
            }

            var unsigned = qualifying.Children.FirstOrDefault();
            if (unsigned is { ContentEnd: < 0 } || unsigned?.Children.Count > 1)
            {
                return null;
            }

            var properties = unsigned?.Children.FirstOrDefault();
            if (properties is { ContentEnd: < 0 })
            {
                return null;
            }

            signatures.Add(new XadesSignaturePlaces(qualifying, unsigned, properties));
        }

        var preamble = file[..PreambleLength(file)];
        Encoding encoding = preamble.Length == 2 ? new UnicodeEncoding(bigEndian: preamble[0] == 0xFE, byteOrderMark: false, throwOnInvalidBytes: true) : StrictUtf8;
        return new XadesLayout(text, preamble, encoding, signatures);
    }

    /// <summary>
    /// The places of the signatures of a text and of the elements on <see cref="PropertiesPath"/> inside them.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The signatures in document order, or <see langword="null"/> when the text is no XML or a signature lies inside
    /// another.</returns>
    /// <exception cref="XadesLimitException">The text goes beyond a limit.</exception>
    private static List<XadesPlace>? PlacesIn(string text, XadesBudget budget)
    {
        var lines = LineStarts(text, budget);
        var signatures = new List<XadesPlace>();

        // The elements the reader is inside of, and how deep on the path each stands (-1 for one beside it).
        var open = new Stack<(XadesPlace? Place, int Level)>();
        var depthOfSignature = -1;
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
                if (reader.NodeType == XmlNodeType.EndElement)
                {
                    var (closed, _) = open.Pop();
                    if (reader.Depth == depthOfSignature)
                    {
                        depthOfSignature = -1;
                    }

                    if (closed is null)
                    {
                        continue;
                    }

                    var endName = Offset(lines, position.LineNumber, position.LinePosition);
                    if (endName < 2 || endName > text.Length || text[endName - 2] != '<' || text[endName - 1] != '/' || TagEnd(text, endName) is not (> 0 and var end))
                    {
                        return null;
                    }

                    closed.Close(endName - 2, end);
                }
                else if (reader.NodeType == XmlNodeType.Element)
                {
                    var isSignature = reader.LocalName == PropertiesPath[0].Name && reader.NamespaceURI == PropertiesPath[0].Namespace;
                    if (isSignature && depthOfSignature >= 0)
                    {
                        return null;
                    }

                    var parent = open.TryPeek(out var around) ? around : (Place: null, Level: -1);
                    var level = isSignature ? 0 : LevelUnder(parent.Level, reader.LocalName, reader.NamespaceURI);
                    XadesPlace? place = null;
                    if (level >= 0)
                    {
                        var name = Offset(lines, position.LineNumber, position.LinePosition);
                        if (name < 1 || name > text.Length || text[name - 1] != '<' || TagEnd(text, name) is not (> 0 and var contentStart))
                        {
                            return null;
                        }

                        place = new XadesPlace(name - 1, contentStart);
                        (isSignature ? signatures : parent.Place!.Children).Add(place);
                    }

                    if (!reader.IsEmptyElement)
                    {
                        open.Push((place, level));
                        depthOfSignature = isSignature ? reader.Depth : depthOfSignature;
                    }
                }
            }
        }
        catch (XmlException)
        {
            return null;
        }

        return signatures;
    }

    /// <summary>
    /// How deep on <see cref="PropertiesPath"/> an element stands.
    /// </summary>
    /// <param name="parent">The level of the element around it, or -1.</param>
    /// <param name="name">Its name.</param>
    /// <param name="space">Its namespace.</param>
    /// <returns>The level; the one after the path for a property; -1 for an element beside the path.</returns>
    private static int LevelUnder(int parent, string name, string space)
    {
        var level = parent + 1;
        if (parent < 0 || level > PropertiesPath.Length)
        {
            return -1;
        }

        return level == PropertiesPath.Length || PropertiesPath[level] == (name, space) ? level : -1;
    }
}
