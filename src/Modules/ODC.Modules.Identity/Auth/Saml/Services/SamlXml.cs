using System.Xml;

namespace ODC.Modules.Identity.Auth.Saml.Services;

/// <summary>
/// Reads the XML of a stranger: no document type, so no entities; nothing fetched; a bound on the length, the depth, the nodes
/// and the attributes, checked by a reader that builds nothing before the document is built.
/// </summary>
internal static class SamlXml
{
    /// <summary>The longest document, in characters.</summary>
    public const int MaxLength = 256 * 1024;

    /// <summary>The deepest element.</summary>
    private const int MaxDepth = 32;

    /// <summary>The most nodes.</summary>
    private const int MaxNodes = 10_000;

    /// <summary>The most attributes of one element.</summary>
    private const int MaxAttributes = 64;

    /// <summary>
    /// Reads a document.
    /// </summary>
    /// <param name="text">The document.</param>
    /// <returns>The document, or <see langword="null"/> when it is none or goes beyond a limit.</returns>
    public static XmlDocument? Read(string text)
    {
        if (text.Length > MaxLength)
        {
            return null;
        }

        try
        {
            if (!KeepsToLimits(text))
            {
                return null;
            }

            // The white space stays: it is under the signature.
            var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
            using var reader = Open(text);
            document.Load(reader);
            return document;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>
    /// The elements right under another one, by their name.
    /// </summary>
    /// <param name="parent">The element.</param>
    /// <param name="name">The local name.</param>
    /// <param name="space">The namespace.</param>
    /// <returns>The elements.</returns>
    public static List<XmlElement> Children(XmlElement parent, string name, string space)
        => [.. Children(parent).Where(e => Is(e, name, space))];

    /// <summary>
    /// The elements right under another one.
    /// </summary>
    /// <param name="parent">The element.</param>
    /// <returns>The elements.</returns>
    public static List<XmlElement> Children(XmlElement parent) => [.. parent.ChildNodes.OfType<XmlElement>()];

    /// <summary>
    /// The one element of a name right under another one.
    /// </summary>
    /// <param name="parent">The element.</param>
    /// <param name="name">The local name.</param>
    /// <param name="space">The namespace.</param>
    /// <returns>The element, or <see langword="null"/> when there is none or more than one.</returns>
    public static XmlElement? Single(XmlElement? parent, string name, string space)
        => parent is not null && Children(parent, name, space) is [var only] ? only : null;

    /// <summary>
    /// Whether an element has a name.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="name">The local name.</param>
    /// <param name="space">The namespace.</param>
    /// <returns>The result.</returns>
    public static bool Is(XmlElement element, string name, string space) => element.LocalName == name && element.NamespaceURI == space;

    /// <summary>
    /// The whole text of an element: what stands before and after a comment alike, so <c>admin@a.example&lt;!-- --&gt;.evil.example</c>
    /// is never read as its beginning alone.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The text without the white space around it, or <see langword="null"/> when it is empty or holds elements.</returns>
    public static string? TextOf(XmlElement? element)
        => element is not null && Children(element).Count == 0 && element.InnerText.Trim() is { Length: > 0 } text ? text : null;

    /// <summary>
    /// Opens a reader of a document.
    /// </summary>
    /// <param name="text">The document.</param>
    /// <returns>The reader.</returns>
    private static XmlReader Open(string text) => XmlReader.Create(
        new StringReader(text),
        new XmlReaderSettings { CloseInput = true, DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = MaxLength, XmlResolver = null });

    /// <summary>
    /// Walks a document once, building nothing.
    /// </summary>
    /// <param name="text">The document.</param>
    /// <returns>Whether it keeps to the limits and holds no processing instruction.</returns>
    /// <exception cref="XmlException">It is no XML, or has a document type.</exception>
    private static bool KeepsToLimits(string text)
    {
        using var reader = Open(text);
        var nodes = 0;
        while (reader.Read())
        {
            nodes += 1 + reader.AttributeCount;
            if (nodes > MaxNodes || reader.Depth > MaxDepth || reader.AttributeCount > MaxAttributes || reader.NodeType == XmlNodeType.ProcessingInstruction)
            {
                return false;
            }
        }

        return true;
    }
}
