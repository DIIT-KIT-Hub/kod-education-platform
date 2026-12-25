using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// Builds small Word files for the tests of templates and reads the text of filled ones.
/// </summary>
internal static class DocxFixture
{
    /// <summary>
    /// The name of the main text.
    /// </summary>
    public const string Main = "word/document.xml";

    /// <summary>
    /// The WordprocessingML namespace.
    /// </summary>
    private const string Namespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>
    /// The type of the main text of an ordinary document.
    /// </summary>
    private const string MainType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";

    /// <summary>
    /// A paragraph whose text stands in the given runs.
    /// </summary>
    /// <param name="runs">The texts of the runs.</param>
    /// <returns>The XML.</returns>
    public static string Paragraph(params string[] runs)
        => $"<w:p>{string.Concat(runs.Select(static r => $"<w:r><w:t xml:space=\"preserve\">{r}</w:t></w:r>"))}</w:p>";

    /// <summary>
    /// Builds a file.
    /// </summary>
    /// <param name="body">The XML of the body.</param>
    /// <param name="header">The XML of a header, when there is one.</param>
    /// <param name="footer">The XML of a footer, when there is one.</param>
    /// <param name="mainType">The content type of the main text (an ordinary document by default).</param>
    /// <param name="relations">Relations of the main text (XML elements).</param>
    /// <param name="more">More parts: the name and the content.</param>
    /// <returns>The file.</returns>
    public static byte[] Build(string body, string? header = null, string? footer = null, string? mainType = null, string relations = "", params (string Name, byte[] Content)[] more)
    {
        var types = new StringBuilder($"<Override PartName=\"/{Main}\" ContentType=\"{mainType ?? MainType}\"/>");
        var parts = new List<(string Name, byte[] Content)>
        {
            (Main, Xml($"<w:document xmlns:w=\"{Namespace}\"><w:body>{body}</w:body></w:document>")),
            ("_rels/.rels", Xml("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>")),
            ("word/_rels/document.xml.rels", Xml($"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">{relations}</Relationships>")),
        };
        foreach (var (kind, tag, xml) in ((string, string, string?)[])[("header", "hdr", header), ("footer", "ftr", footer)])
        {
            if (xml is not null)
            {
                _ = types.Append(CultureInfo.InvariantCulture, $"<Override PartName=\"/word/{kind}1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.{kind}+xml\"/>");
                parts.Add(($"word/{kind}1.xml", Xml($"<w:{tag} xmlns:w=\"{Namespace}\">{xml}</w:{tag}>")));
            }
        }

        parts.Insert(0, ("[Content_Types].xml", Xml($"<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">{types}</Types>")));
        return Zip([.. parts, .. more]);
    }

    /// <summary>
    /// Packs parts into a ZIP file.
    /// </summary>
    /// <param name="parts">The parts.</param>
    /// <returns>The file.</returns>
    public static byte[] Zip(params (string Name, byte[] Content)[] parts)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in parts)
            {
                using var stream = archive.CreateEntry(name).Open();
                stream.Write(content);
            }
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// Reads the text of a part, its paragraphs on lines of their own and a line break as a slash.
    /// </summary>
    /// <param name="docx">The file.</param>
    /// <param name="part">The part (the main text by default).</param>
    /// <returns>The text.</returns>
    public static string TextOf(byte[] docx, string part = Main)
    {
        using var archive = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
        using var stream = archive.GetEntry(part)!.Open();
        XNamespace w = Namespace;
        return string.Join('\n', XDocument.Load(stream, LoadOptions.PreserveWhitespace)
            .Descendants(w + "p")
            .Select(p => string.Concat(p.Descendants().Where(e => e.Name == w + "t" || e.Name == w + "br").Select(e => e.Name == w + "br" ? "/" : e.Value))));
    }

    /// <summary>
    /// An XML text as bytes.
    /// </summary>
    /// <param name="xml">The text.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Xml(string xml) => Encoding.UTF8.GetBytes(xml);
}
