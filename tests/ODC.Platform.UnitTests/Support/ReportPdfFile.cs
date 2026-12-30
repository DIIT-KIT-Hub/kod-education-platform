using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// Reads a PDF the report service wrote as a viewer does: through its cross-reference table, page by page, the text by the maps
/// of its fonts.
/// </summary>
internal sealed partial class ReportPdfFile
{
    /// <summary>
    /// The objects by their numbers: the value and the unpacked stream.
    /// </summary>
    private readonly Dictionary<int, (string Value, byte[] Stream)> _objects = [];

    /// <summary>
    /// The characters of the regular font and of the bold one.
    /// </summary>
    private readonly Dictionary<string, Dictionary<string, string>> _maps = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="ReportPdfFile"/> class.
    /// </summary>
    /// <param name="pdf">The file.</param>
    public ReportPdfFile(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        Assert.StartsWith("%PDF-1.7\n", text, StringComparison.Ordinal);
        Assert.EndsWith("%%EOF\n", text, StringComparison.Ordinal);
        Trailer = text[text.LastIndexOf("trailer", StringComparison.Ordinal)..];
        var table = text[Number(StartPattern().Match(Trailer).Groups["number"].Value)..].Split('\n');
        Assert.Equal("xref", table[0]);
        var count = Number(table[1].Split(' ')[1]);
        for (var i = 1; i < count; i++)
        {
            ReadObject(pdf, text, i, Number(table[i + 2][..10]));
        }

        Catalog = _objects[Named(Trailer, "Root")].Value;
        Information = _objects[Named(Trailer, "Info")].Value;
        var pages = ReferencePattern().Matches(Between(_objects[Named(Catalog, "Pages")].Value, "/Kids [", "]")).Select(static m => Number(m.Groups["number"].Value)).ToList();
        var resources = _objects[Named(_objects[pages[0]].Value, "Resources")].Value;
        var fonts = _objects[Named(resources, "Font")].Value;
        foreach (var font in (string[])["F1", "F2"])
        {
            var map = Encoding.ASCII.GetString(_objects[Named(_objects[Named(fonts, font)].Value, "ToUnicode")].Stream);
            _maps[font] = CharacterPattern().Matches(map).ToDictionary(static m => m.Groups["number"].Value, static m => Encoding.BigEndianUnicode.GetString(Convert.FromHexString(m.Groups["text"].Value)));
        }

        Head = [.. TextsOf(_objects[Named(resources, "Hd")].Stream).Select(static t => t.Text)];
        Pages = pages.ConvertAll(number => ReadPage(_objects[number].Value));
    }

    /// <summary>
    /// Gets the end of the file.
    /// </summary>
    public string Trailer { get; }

    /// <summary>
    /// Gets the catalog.
    /// </summary>
    public string Catalog { get; }

    /// <summary>
    /// Gets what is known about the file.
    /// </summary>
    public string Information { get; }

    /// <summary>
    /// Gets the lines of the head shared by the pages.
    /// </summary>
    public IReadOnlyList<string> Head { get; }

    /// <summary>
    /// Gets the pages.
    /// </summary>
    public IReadOnlyList<ReportPdfPage> Pages { get; }

    /// <summary>
    /// The elements of the structure with a tag.
    /// </summary>
    /// <param name="tag">The tag.</param>
    /// <returns>Their dictionaries.</returns>
    public IReadOnlyList<string> Elements(string tag)
        => [.. _objects.Values.Select(static o => o.Value).Where(value => value.StartsWith($"<< /Type /StructElem /S /{tag} ", StringComparison.Ordinal))];

    /// <summary>
    /// Reads a number.
    /// </summary>
    /// <param name="digits">The digits.</param>
    /// <returns>The number.</returns>
    private static int Number(string digits) => int.Parse(digits, CultureInfo.InvariantCulture);

    /// <summary>
    /// The object an entry of a dictionary refers to.
    /// </summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="name">The name of the entry.</param>
    /// <returns>The number of the object.</returns>
    private static int Named(string dictionary, string name)
    {
        var match = Regex.Match(dictionary, $"/{name} (?<number>[0-9]+) 0 R", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
        Assert.True(match.Success, $"/{name} is missing in {dictionary[..Math.Min(200, dictionary.Length)]}");
        return Number(match.Groups["number"].Value);
    }

    /// <summary>
    /// The text between two marks.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="from">The first mark.</param>
    /// <param name="to">The second one.</param>
    /// <returns>What stands between them.</returns>
    private static string Between(string text, string from, string to)
    {
        var start = text.IndexOf(from, StringComparison.Ordinal) + from.Length;
        return text[start..text.IndexOf(to, start, StringComparison.Ordinal)];
    }

    /// <summary>
    /// The start of the cross-reference table.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("startxref\n(?<number>[0-9]+)\n")]
    private static partial Regex StartPattern();

    /// <summary>
    /// A reference to an object.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("(?<number>[0-9]+) 0 R")]
    private static partial Regex ReferencePattern();

    /// <summary>
    /// A character of the map of a font.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("^<(?<number>[0-9A-F]{4})> <(?<text>[0-9A-F]+)>$", RegexOptions.Multiline)]
    private static partial Regex CharacterPattern();

    /// <summary>
    /// A drawn text.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("BT /(?<font>F[12]) (?<size>[0-9.]+) Tf 1 0 0 1 (?<x>[0-9.-]+) (?<y>[0-9.-]+) Tm <(?<glyphs>[0-9A-F]*)> Tj ET")]
    private static partial Regex TextPattern();

    /// <summary>
    /// Reads an object at the place the table names.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="text">The file as text.</param>
    /// <param name="number">The number of the object.</param>
    /// <param name="place">Where it stands.</param>
    private void ReadObject(byte[] pdf, string text, int number, int place)
    {
        var head = $"{number} 0 obj\n";
        Assert.Equal(head, text.Substring(place, head.Length));
        var start = place + head.Length;
        var end = text.IndexOf('\n', start);
        var value = text[start..end];
        var isStream = string.CompareOrdinal(text, end, "\nstream\n", 0, 8) == 0;
        if (!isStream)
        {
            Assert.Equal("\nendobj\n", text.Substring(end, 8));
            _objects[number] = (value, []);
            return;
        }

        var length = Number(value["<< /Length ".Length..].Split(' ')[0]);
        using var packed = new MemoryStream(pdf, end + 8, length);
        using var inflate = new ZLibStream(packed, CompressionMode.Decompress);
        using var content = new MemoryStream();
        inflate.CopyTo(content);
        Assert.Equal("\nendstream\nendobj\n", text.Substring(end + 8 + length, 18));
        _objects[number] = (value, content.ToArray());
    }

    /// <summary>
    /// Reads a page.
    /// </summary>
    /// <param name="page">Its dictionary.</param>
    /// <returns>The page.</returns>
    private ReportPdfPage ReadPage(string page)
    {
        var parts = ReferencePattern().Matches(Between(page, "/Contents [", "]")).Select(m => _objects[Number(m.Groups["number"].Value)].Stream).ToList();
        var box = Between(page, "/MediaBox [", "]").Split(' ').Select(static n => double.Parse(n, CultureInfo.InvariantCulture)).ToList();
        return new ReportPdfPage(box[2], box[3], Encoding.ASCII.GetString(parts[0]), TextsOf(parts[0]), [.. TextsOf(parts[1]).Select(static t => t.Text)]);
    }

    /// <summary>
    /// Reads the texts of a content stream.
    /// </summary>
    /// <param name="content">The stream.</param>
    /// <returns>The lines in the order they are drawn.</returns>
    private List<ReportPdfText> TextsOf(byte[] content)
        => [.. TextPattern().Matches(Encoding.ASCII.GetString(content)).Select(TextOf)];

    /// <summary>
    /// Reads one line of text.
    /// </summary>
    /// <param name="match">Where its operators stand.</param>
    /// <returns>The line.</returns>
    private ReportPdfText TextOf(Match match)
        => new(
            string.Concat(match.Groups["glyphs"].Value.Chunk(4).Select(number => _maps[match.Groups["font"].Value][new string(number)])),
            match.Groups["font"].Value == "F2",
            double.Parse(match.Groups["size"].Value, CultureInfo.InvariantCulture),
            double.Parse(match.Groups["x"].Value, CultureInfo.InvariantCulture),
            double.Parse(match.Groups["y"].Value, CultureInfo.InvariantCulture));
}
