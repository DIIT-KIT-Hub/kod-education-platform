using System.Globalization;
using System.Text;

namespace ODC.Platform.Infrastructure.Pdf;

/// <summary>
/// The characters of one font a PDF uses. Each gets a number of its own, not that of its glyph: the Cyrillic and the Latin
/// "А" may share a glyph, and text copied or searched must come out as it was written.
/// </summary>
/// <param name="font">The font.</param>
/// <param name="showsMissing">Whether a character the font lacks is drawn as the box of an unknown one and still copied as it was
/// written: a report never fails for a name in another script. A document of an organization is refused instead.</param>
public sealed class PdfFontUse(IPdfFont font, bool showsMissing = false)
{
    /// <summary>
    /// The characters shown with the glyph of another when the font has none of their own: the letter apostrophe of the
    /// Ukrainian keyboard, hyphens and spaces of other widths, primes.
    /// </summary>
    private static readonly Dictionary<int, int> Lookalikes = new()
    {
        [0x02BC] = 0x2019,
        [0x2010] = '-',
        [0x2011] = '-',
        [0x2032] = '\'',
        [0x2033] = '"',
        [0x00A0] = ' ',
        [0x202F] = ' ',
        [0x2002] = ' ',
        [0x2003] = ' ',
        [0x2007] = ' ',
        [0x2009] = ' ',
        [0x200A] = ' ',
    };

    /// <summary>
    /// The numbers of the characters.
    /// </summary>
    private readonly Dictionary<int, ushort> _numbers = [];

    /// <summary>
    /// The characters in the order of their numbers, the first of which is one.
    /// </summary>
    private readonly List<(int CodePoint, ushort Glyph)> _characters = [];

    /// <summary>
    /// Gets the font.
    /// </summary>
    public IPdfFont Font => font;

    /// <summary>
    /// Gets a value indicating whether nothing is written with the font.
    /// </summary>
    public bool IsEmpty => _characters.Count == 0;

    /// <summary>
    /// Takes a character into use.
    /// </summary>
    /// <param name="codePoint">The character.</param>
    /// <param name="number">Its number in the PDF.</param>
    /// <param name="width">Its width in thousandths of the size.</param>
    /// <returns>Whether it is written.</returns>
    public bool TryUse(int codePoint, out ushort number, out int width)
    {
        if (!_numbers.TryGetValue(codePoint, out number))
        {
            var glyph = font.GlyphOf(codePoint);
            if (glyph == 0 && Lookalikes.TryGetValue(codePoint, out var lookalike))
            {
                glyph = font.GlyphOf(lookalike);
            }

            if ((glyph == 0 && !showsMissing) || _characters.Count == ushort.MaxValue)
            {
                width = 0;
                return false;
            }

            _characters.Add((codePoint, glyph));
            number = (ushort)_characters.Count;
            _numbers.Add(codePoint, number);
        }

        width = font.WidthOf(_characters[number - 1].Glyph);
        return true;
    }

    /// <summary>
    /// Writes the font with the characters in use.
    /// </summary>
    /// <param name="pdf">The objects of the PDF.</param>
    /// <returns>The number of the object of the font.</returns>
    public int Write(IPdfObjects pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        var program = pdf.AddStream(font.Program.Span, $"/Length1 {Number(font.Program.Length)}");
        var descriptor = pdf.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"<< /Type /FontDescriptor /FontName /{font.Name} /Flags {(font.IsBold ? 262176 : 32)} /FontBBox [{string.Join(' ', font.Box)}] /ItalicAngle 0 /Ascent {font.Ascent} /Descent {font.Descent} /CapHeight {font.CapHeight} /StemV {(font.IsBold ? 140 : 80)} /FontFile2 {program} 0 R >>"));

        var glyphs = new byte[(_characters.Count + 1) * 2];
        for (var i = 0; i < _characters.Count; i++)
        {
            glyphs[(i + 1) * 2] = (byte)(_characters[i].Glyph >> 8);
            glyphs[((i + 1) * 2) + 1] = (byte)_characters[i].Glyph;
        }

        var map = pdf.AddStream(glyphs);
        var widths = string.Join(' ', _characters.Select(c => Number(font.WidthOf(c.Glyph))));
        var descendant = pdf.Add($"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /{font.Name} /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor {Number(descriptor)} 0 R /DW 1000 /W [1 [{widths}]] /CIDToGIDMap {Number(map)} 0 R >>");
        var unicode = pdf.AddStream(Encoding.ASCII.GetBytes(ToUnicode()));
        return pdf.Add($"<< /Type /Font /Subtype /Type0 /BaseFont /{font.Name} /Encoding /Identity-H /DescendantFonts [{Number(descendant)} 0 R] /ToUnicode {Number(unicode)} 0 R >>");
    }

    /// <summary>
    /// Writes a number as PDF does.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>The digits.</returns>
    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The map from the numbers back to the characters.
    /// </summary>
    /// <returns>The program of the map.</returns>
    private string ToUnicode()
    {
        var map = new StringBuilder("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n");
        for (var from = 0; from < _characters.Count; from += 100)
        {
            var count = Math.Min(100, _characters.Count - from);
            _ = map.Append(CultureInfo.InvariantCulture, $"{count} beginbfchar\n");
            for (var i = from; i < from + count; i++)
            {
                var text = Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(char.ConvertFromUtf32(_characters[i].CodePoint)));
                _ = map.Append(CultureInfo.InvariantCulture, $"<{i + 1:X4}> <{text}>\n");
            }

            _ = map.Append("endbfchar\n");
        }

        return map.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n").ToString();
    }
}
