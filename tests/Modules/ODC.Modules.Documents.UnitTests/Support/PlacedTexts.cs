using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ODC.Modules.Documents.Composition.Writing.Services;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// Reads what the cabinet's writer drew, through the strict reader of the signatures: where every text stands.
/// </summary>
internal static partial class PlacedTexts
{
    /// <summary>
    /// Reads the texts of every page.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <returns>The texts in the order they are drawn.</returns>
    public static List<PlacedText> Read(byte[] pdf)
    {
        var file = PdfFile.Read(pdf, pdf.Length, new PdfBudget(PdfLimits.Default));
        file.CheckObjects();
        var maps = Streams(file, pdf, UnicodePattern()).ConvertAll(static map => CharacterPattern().Matches(map)
            .ToDictionary(static m => m.Groups["number"].Value, static m => (char)int.Parse(m.Groups["text"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
        List<PlacedText> texts = [];
        var page = 0;
        foreach (var content in Streams(file, pdf, ContentPattern()))
        {
            page++;
            foreach (Match drawn in TextPattern().Matches(content))
            {
                var isBold = drawn.Groups["font"].Value == "2";
                var hexadecimal = StretchPattern().Replace(drawn.Groups["glyphs"].Value, string.Empty);
                var text = string.Concat(hexadecimal.Chunk(4).Select(number => maps[isBold ? 1 : 0][new string(number)]));
                var size = Number(drawn.Groups["size"].Value);
                texts.Add(new PlacedText(page, isBold, size, Number(drawn.Groups["x"].Value), Number(drawn.Groups["y"].Value), Measure(text, isBold, size), text.Replace('\u00a0', ' ')));
            }
        }

        return texts;
    }

    /// <summary>
    /// Counts the filled lines of a page: the underlines, the ruled blanks among them.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <returns>The number on the first page.</returns>
    public static int UnderlinesOf(byte[] pdf)
        => Streams(PdfFile.Read(pdf, pdf.Length, new PdfBudget(PdfLimits.Default)), pdf, ContentPattern())[0].Split(" re f\n").Length - 1;

    /// <summary>
    /// Measures a text.
    /// </summary>
    /// <param name="text">The characters.</param>
    /// <param name="isBold">Whether the font is the bold one.</param>
    /// <param name="size">The size.</param>
    /// <returns>The width in points.</returns>
    private static double Measure(string text, bool isBold, double size)
    {
        var font = isBold ? PdfFonts.Embedded.Bold : PdfFonts.Embedded.Regular;
        return text.Sum(character => font.WidthOf(font.GlyphOf(character))) * size / 1000;
    }

    /// <summary>
    /// Reads a number of a content stream.
    /// </summary>
    /// <param name="digits">The digits.</param>
    /// <returns>The number.</returns>
    private static double Number(string digits) => double.Parse(digits, CultureInfo.InvariantCulture);

    /// <summary>
    /// Unpacks the streams that references of one kind name, in the order of the file.
    /// </summary>
    /// <param name="file">The file as the strict reader reads it.</param>
    /// <param name="pdf">Its bytes.</param>
    /// <param name="reference">The form of the reference.</param>
    /// <returns>The contents of the streams.</returns>
    private static List<string> Streams(PdfFile file, byte[] pdf, Regex reference)
        => [.. reference.Matches(Encoding.Latin1.GetString(pdf)).Select(m => Encoding.ASCII.GetString(file.Decode(file.Get(int.Parse(m.Groups["number"].Value, CultureInfo.InvariantCulture))!)))];

    /// <summary>
    /// The reference of a page to what it draws.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("/Contents (?<number>[0-9]+) 0 R", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 5000)]
    private static partial Regex ContentPattern();

    /// <summary>
    /// The reference of a font to its map to Unicode; the regular font is written first.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("/ToUnicode (?<number>[0-9]+) 0 R", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 5000)]
    private static partial Regex UnicodePattern();

    /// <summary>
    /// A character of such a map.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("^<(?<number>[0-9A-F]{4})> <(?<text>[0-9A-F]{4})>$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.Multiline, matchTimeoutMilliseconds: 5000)]
    private static partial Regex CharacterPattern();

    /// <summary>
    /// A drawn text.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"BT /F(?<font>[12]) (?<size>[0-9.]+) Tf 1 0 [0-9.]+ 1 (?<x>[0-9.-]+) (?<y>[0-9.-]+) Tm \[<(?<glyphs>[^\]]*)>\] TJ ET", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 5000)]
    private static partial Regex TextPattern();

    /// <summary>
    /// The stretch between two words of a justified line.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("> [0-9.-]+ <", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
    private static partial Regex StretchPattern();
}
