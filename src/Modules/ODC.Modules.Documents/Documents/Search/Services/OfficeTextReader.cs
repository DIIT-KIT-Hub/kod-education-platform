using System.Diagnostics;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using ODC.Processing.Core.Workbooks;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Reads the text of office documents: DOCX, XLSX (the texts of the cells, not the numbers) and ODT, ODS. Each is a ZIP of XML
/// parts: the package is checked before anything is unpacked (<see cref="WorkbookGuard"/>), the XML is read as a stream
/// without DTD, entities or a resolver, and the whole within a deadline.
/// </summary>
internal static partial class OfficeTextReader
{
    /// <summary>
    /// How long one file is read at most.
    /// </summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The elements that end a word or a paragraph (the local names of all the formats).
    /// </summary>
    private static readonly HashSet<string> Breaks = new(StringComparer.Ordinal) { "p", "h", "tab", "br", "cr", "tc", "s", "line-break", "si", "is" };

    /// <summary>
    /// The elements left out whole: the older form of a drawing beside the newer one, deleted text kept by the tracking of
    /// changes, the reading of Asian words beside them.
    /// </summary>
    private static readonly HashSet<string> Skipped = new(StringComparer.Ordinal) { "Fallback", "tracked-changes", "rPh" };

    /// <summary>
    /// Reads a Word document: its body, then its notes, headers and footers.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="text">Where the text goes.</param>
    public static void ReadWord(byte[] content, TextCollector text)
        => Read(content, text, static name => name == "word/document.xml" ? 0 : WordNotesPattern().IsMatch(name) ? 1 : null, "t", null);

    /// <summary>
    /// Reads a workbook: the shared texts, then the texts written in the cells themselves.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="text">Where the text goes.</param>
    public static void ReadWorkbook(byte[] content, TextCollector text)
        => Read(content, text, static name => name == "xl/sharedStrings.xml" ? 0 : SheetPattern().IsMatch(name) ? 1 : null, "t", null);

    /// <summary>
    /// Reads an OpenDocument text or spreadsheet.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="text">Where the text goes.</param>
    public static void ReadOpenDocument(byte[] content, TextCollector text)
        => Read(content, text, static name => name == "content.xml" ? 0 : null, null, "body");

    /// <summary>
    /// Reads the parts of a package.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="text">Where the text goes.</param>
    /// <param name="order">The place of a part among those read, by its name, or <see langword="null"/> for one that is not.</param>
    /// <param name="element">The element whose text is taken, or <see langword="null"/> for every one.</param>
    /// <param name="root">The element the text stands in, or <see langword="null"/> for the whole part.</param>
    private static void Read(byte[] content, TextCollector text, Func<string, int?> order, string? element, string? root)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(text);
        var started = Stopwatch.GetTimestamp();
        try
        {
            using var stream = new MemoryStream(content, writable: false);
            if (WorkbookGuard.Check(stream, WorkbookGuard.MaxUnpackedSize) != PackageVerdict.Sound)
            {
                throw new TextExtractionException("The package is damaged or unpacks into too much.");
            }

            using var package = new ZipArchive(stream, ZipArchiveMode.Read);
            var parts = package.Entries
                .Select(entry => (Entry: entry, Order: order(entry.FullName)))
                .Where(static part => part.Order is not null)
                .OrderBy(static part => part.Order)
                .ThenBy(static part => part.Entry.FullName, StringComparer.Ordinal)
                .ToList();
            if (parts.Count == 0)
            {
                throw new TextExtractionException("The package has no document.");
            }

            foreach (var part in parts)
            {
                using var xml = part.Entry.Open();
                ReadPart(xml, text, element, root, started);
                if (text.IsFull)
                {
                    return;
                }
            }
        }
        catch (Exception exception) when (exception is XmlException or InvalidDataException or NotSupportedException or IOException)
        {
            throw new TextExtractionException("The package cannot be read.", exception);
        }
    }

    /// <summary>
    /// Reads the text of an XML part.
    /// </summary>
    /// <param name="stream">The part.</param>
    /// <param name="text">Where the text goes.</param>
    /// <param name="element">The element whose text is taken, or <see langword="null"/> for every one.</param>
    /// <param name="root">The element the text stands in, or <see langword="null"/> for the whole part.</param>
    /// <param name="started">When the file was begun.</param>
    private static void ReadPart(Stream stream, TextCollector text, string? element, string? root, long started)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = WorkbookGuard.MaxUnpackedSize,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
        };
        using var reader = XmlReader.Create(stream, settings);
        var layout = text.KeepsLines ? new OfficeTextLayout(text) : null;
        var inside = root is null;
        var taken = element is null;
        var more = reader.Read();
        while (more && !text.IsFull)
        {
            if (Stopwatch.GetElapsedTime(started) > Deadline)
            {
                throw new TextExtractionException("The file took longer than its deadline.") { Code = TextFailureCodes.TooComplex };
            }

            switch (reader.NodeType)
            {
                case XmlNodeType.Element when Skipped.Contains(reader.LocalName):
                    // Goes to the node after the element, which is still to be looked at.
                    reader.Skip();
                    more = !reader.EOF;
                    continue;
                case XmlNodeType.Element:
                    inside |= reader.LocalName == root;
                    taken |= reader.LocalName == element && !reader.IsEmptyElement;
                    if (reader.IsEmptyElement && Breaks.Contains(reader.LocalName))
                    {
                        text.Space();
                    }

                    layout?.Begin(reader.LocalName, reader.IsEmptyElement);

                    break;
                case XmlNodeType.EndElement:
                    taken = element is null || (taken && reader.LocalName != element);
                    if (Breaks.Contains(reader.LocalName))
                    {
                        text.Space();
                    }

                    layout?.End(reader.LocalName);

                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace when inside && taken:
                    text.Append(reader.Value);
                    break;
                case XmlNodeType.Whitespace when inside && taken && element is not null:
                    text.Space();
                    break;
                default:
                    break;
            }

            more = reader.Read();
        }

        text.Line();
    }

    /// <summary>
    /// The parts of a Word document besides its body.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("^word/(?:footnotes|endnotes|header[0-9]+|footer[0-9]+)\\.xml$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WordNotesPattern();

    /// <summary>
    /// The sheets of a workbook.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("^xl/worksheets/[^/]+\\.xml$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SheetPattern();
}
