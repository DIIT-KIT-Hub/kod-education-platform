using System.Text;
using ODC.Platform.Shared.Text;

namespace ODC.Platform.Infrastructure.Pdf;

/// <summary>
/// Breaks paragraphs into lines.
/// </summary>
/// <param name="regular">The font of plain text.</param>
/// <param name="bold">The font of bold text.</param>
public sealed class LineBreaker(PdfFontUse regular, PdfFontUse bold)
{
    /// <summary>
    /// The size of plain text.
    /// </summary>
    public const double BodySize = 12;

    /// <summary>
    /// How far each list moves its items to the right.
    /// </summary>
    private const double ListIndent = 24;

    /// <summary>
    /// The characters no font shows and nobody misses: a soft hyphen, joiners, marks of direction and of the byte order.
    /// </summary>
    private static readonly HashSet<int> Invisible = [0x00AD, 0x200B, 0x200C, 0x200D, 0x200E, 0x200F, 0x202A, 0x202B, 0x202C, 0x202D, 0x202E, 0x2060, 0x2066, 0x2067, 0x2068, 0x2069, 0xFE0E, 0xFE0F, 0xFEFF];

    /// <summary>
    /// The sizes of plain text and of the headings by their levels.
    /// </summary>
    private static readonly double[] Sizes = [BodySize, 16, 14, 12.5];

    /// <summary>
    /// The space above a paragraph and above the headings by their levels.
    /// </summary>
    private static readonly double[] Spaces = [5, 14, 12, 10];

    /// <summary>
    /// The characters no font of the PDF has.
    /// </summary>
    private readonly SortedSet<int> _missing = [];

    /// <summary>
    /// Gets the characters that cannot be shown.
    /// </summary>
    public IReadOnlyCollection<int> Missing => _missing;

    /// <summary>
    /// The width of characters.
    /// </summary>
    /// <param name="glyphs">The characters.</param>
    /// <param name="size">The size of the text.</param>
    /// <returns>The width in points.</returns>
    public static double Measure(IReadOnlyList<LaidGlyph> glyphs, double size) => glyphs.Sum(static g => (long)g.Width) * size / 1000;

    /// <summary>
    /// Breaks a paragraph.
    /// </summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="room">The width of its column.</param>
    /// <param name="scale">How large the text is beside the usual one.</param>
    /// <param name="firstIndent">How far the first line is moved to the right.</param>
    /// <returns>The lines, one at least.</returns>
    public List<LaidLine> Break(TextParagraph paragraph, double room, double scale = 1, double firstIndent = 0)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        var size = Sizes[paragraph.Heading] * scale;

        // Lists nested without end still leave half of the column to the text.
        var left = Math.Min(paragraph.Indent * ListIndent * scale, room / 2);
        var marker = paragraph.Marker is null ? [] : Shape(paragraph.Marker, TextStyle.None);
        var before = (paragraph.Indent > 0 ? Spaces[0] / 2 : Spaces[paragraph.Heading]) * scale;
        var lines = new List<LaidLine>();
        foreach (var part in Parts(paragraph))
        {
            var first = lines.Count == 0 ? firstIndent : 0;
            foreach (var (glyphs, isLast) in Wrap(part, (room - left) * 1000 / size, first * 1000 / size))
            {
                var indent = lines.Count == 0 ? firstIndent : 0;
                var alignment = paragraph.Alignment == TextAlignment.Justify && isLast ? TextAlignment.Left : paragraph.Alignment;
                lines.Add(new LaidLine(glyphs, lines.Count == 0 ? marker : [], size, left + indent, room - left - indent, lines.Count == 0 ? before : 0, alignment, paragraph.Heading > 0));
            }
        }

        return lines;
    }

    /// <summary>
    /// Turns text into characters of the fonts.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="style">The style.</param>
    /// <returns>The characters.</returns>
    public List<LaidGlyph> Shape(string text, TextStyle style)
    {
        ArgumentNullException.ThrowIfNull(text);
        var font = style.HasFlag(TextStyle.Bold) ? bold : regular;
        var glyphs = new List<LaidGlyph>(text.Length);
        foreach (var rune in UnicodeText.ToComposed(UnicodeText.WithoutNoncharacters(text)).EnumerateRunes())
        {
            if (Invisible.Contains(rune.Value) || Rune.IsControl(rune))
            {
                continue;
            }

            if (font.TryUse(rune.Value, out var number, out var width))
            {
                glyphs.Add(new LaidGlyph(rune.Value, number, width, style));
            }
            else
            {
                _ = _missing.Add(rune.Value);
            }
        }

        return glyphs;
    }

    /// <summary>
    /// Breaks characters into lines, each as long as fits: at a space, after a hyphen or a dash inside a word, and inside a word
    /// longer than a line.
    /// </summary>
    /// <param name="glyphs">The characters.</param>
    /// <param name="room">The width in thousandths of the size.</param>
    /// <param name="firstIndent">How much less of it the first line has.</param>
    /// <returns>The lines without the spaces at their ends.</returns>
    private static IEnumerable<(IReadOnlyList<LaidGlyph> Glyphs, bool IsLast)> Wrap(List<LaidGlyph> glyphs, double room, double firstIndent)
    {
        var start = 0;
        while (true)
        {
            var width = 0L;
            var most = start == 0 ? room - firstIndent : room;
            var at = start;
            var chance = -1;
            while (at < glyphs.Count)
            {
                var glyph = glyphs[at];

                // A space never begins a line, so one beyond the edge does no harm.
                if (width + glyph.Width > most && !glyph.IsSpace && at > start)
                {
                    break;
                }

                width += glyph.Width;
                at++;
                if (glyph.IsSpace || (glyph.CodePoint is '-' or 0x2013 or 0x2014 && at - 2 >= start && !glyphs[at - 2].IsSpace))
                {
                    chance = at;
                }
            }

            if (at == glyphs.Count)
            {
                yield return (Trim(glyphs, start, at), true);
                yield break;
            }

            var end = chance > start ? chance : at;
            yield return (Trim(glyphs, start, end), false);
            start = end;
        }
    }

    /// <summary>
    /// Takes a line without the spaces at its end.
    /// </summary>
    /// <param name="glyphs">The characters of the paragraph.</param>
    /// <param name="start">Where the line begins.</param>
    /// <param name="end">Where the next one begins.</param>
    /// <returns>The characters of the line.</returns>
    private static List<LaidGlyph> Trim(List<LaidGlyph> glyphs, int start, int end)
    {
        while (end > start && glyphs[end - 1].IsSpace)
        {
            end--;
        }

        return glyphs.GetRange(start, end - start);
    }

    /// <summary>
    /// The characters of a paragraph between the line breaks its author made.
    /// </summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns>The parts, one at least.</returns>
    private List<List<LaidGlyph>> Parts(TextParagraph paragraph)
    {
        List<List<LaidGlyph>> parts = [[]];
        foreach (var span in paragraph.Spans)
        {
            var lines = span.Text.Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    parts.Add([]);
                }

                parts[^1].AddRange(Shape(lines[i], span.Style));
            }
        }

        return parts;
    }
}
