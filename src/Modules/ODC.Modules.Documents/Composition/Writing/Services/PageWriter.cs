using System.Globalization;
using System.Text;
using ODC.Platform.Infrastructure.Pdf;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// Lays lines and tables on A4 pages with the margins of an official document (30 mm at the left, 10 at the right, 20 at the
/// top and the bottom) and writes what each page draws.
/// </summary>
/// <param name="breaker">Breaks the paragraphs into lines.</param>
internal sealed class PageWriter(LineBreaker breaker)
{
    /// <summary>
    /// The width of a page in points.
    /// </summary>
    public const double PageWidth = 595.276;

    /// <summary>
    /// The height of a page.
    /// </summary>
    public const double PageHeight = 841.89;

    /// <summary>
    /// How many pages a text may take.
    /// </summary>
    public const int MaxPages = 500;

    /// <summary>
    /// The size of what stands at the top and the bottom of every page.
    /// </summary>
    public const double MarginSize = 8;

    /// <summary>
    /// A millimetre.
    /// </summary>
    public const double Millimetre = 72 / 25.4;

    /// <summary>
    /// The left margin.
    /// </summary>
    private const double Left = 30 * Millimetre;

    /// <summary>
    /// The margins above and below the text.
    /// </summary>
    private const double Edge = 20 * Millimetre;

    /// <summary>
    /// How high the text of a page is.
    /// </summary>
    private const double Column = PageHeight - (2 * Edge);

    /// <summary>
    /// The space between the border of a cell and its text.
    /// </summary>
    private const double Padding = 4;

    /// <summary>
    /// How large the text of a table is beside the usual one.
    /// </summary>
    private const double TableScale = 0.875;

    /// <summary>
    /// The space above and below a table.
    /// </summary>
    private const double TableSpace = 8;

    /// <summary>
    /// How much an italic letter leans: the tangent of twelve degrees.
    /// </summary>
    private const double Slant = 0.2126;

    /// <summary>
    /// What the pages draw.
    /// </summary>
    private readonly List<StringBuilder> _pages = [new()];

    /// <summary>
    /// How much of the current page is taken, from the top of the text.
    /// </summary>
    private double _taken;

    /// <summary>
    /// Gets the width of the text.
    /// </summary>
    public static double Room => PageWidth - Left - (10 * Millimetre);

    /// <summary>
    /// Gets what the pages draw.
    /// </summary>
    public IReadOnlyList<StringBuilder> Pages => _pages;

    /// <summary>
    /// Lays paragraphs and tables one after another.
    /// </summary>
    /// <param name="blocks">The paragraphs and tables.</param>
    /// <param name="firstIndent">How far the first line of a plain paragraph is moved to the right.</param>
    public void Lay(IReadOnlyList<TextBlock> blocks, double firstIndent = 0)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        foreach (var block in blocks)
        {
            if (block is TextTable table)
            {
                LayTable(table);
            }
            else if (block is TextParagraph paragraph)
            {
                var isPlain = paragraph is { Heading: 0, Indent: 0, Alignment: TextAlignment.Left or TextAlignment.Justify };
                Lay(breaker.Break(paragraph, Room, firstIndent: isPlain ? firstIndent : 0));
            }
        }
    }

    /// <summary>
    /// Lays two short texts on one line, at the left and at the right; those too long for one line take two.
    /// </summary>
    /// <param name="left">The text at the left.</param>
    /// <param name="right">The text at the right.</param>
    public void LaySides(string left, string right)
    {
        var first = breaker.Break(new TextParagraph([new TextSpan(left, TextStyle.None)], TextAlignment.Left, 0, 0, null), Room);
        var second = breaker.Break(new TextParagraph([new TextSpan(right, TextStyle.None)], TextAlignment.Right, 0, 0, null), Room);
        var fit = first.Count == 1 && second.Count == 1 && LineBreaker.Measure(first[0].Glyphs, first[0].Size) + LineBreaker.Measure(second[0].Glyphs, second[0].Size) + LineBreaker.BodySize < Room;
        Lay(first);
        if (fit)
        {
            Draw(_pages[^1], second[0], Left, _taken - second[0].Height);
        }
        else
        {
            Lay(second);
        }
    }

    /// <summary>
    /// Leaves a space before what follows; none at the top of a page.
    /// </summary>
    /// <param name="space">The space.</param>
    public void Skip(double space) => _taken += _taken > 0 ? space : 0;

    /// <summary>
    /// Lays columns side by side: they go to the next page together when they fit there, else each goes on from page to page.
    /// </summary>
    /// <param name="columns">The columns.</param>
    public void LayColumns(IReadOnlyList<LaidColumn> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        const double Least = 2 * LineBreaker.BodySize * LaidLine.Leading;
        var rest = columns.Select(static c => (Column: c, Lines: new Queue<LaidLine>(c.Lines))).ToList();
        var height = rest.Max(static r => HeightOf(r.Lines));
        if (_taken > 0 && _taken + height > Column && (height <= Column || Column - _taken < Least))
        {
            Turn();
        }

        var fits = _taken + height <= Column;
        while (true)
        {
            var reached = _taken;
            foreach (var (column, lines) in rest)
            {
                var top = _taken + (fits && column.IsAtBottom ? height - HeightOf(lines) : 0);
                var isFirst = true;
                while (lines.TryPeek(out var line) && (isFirst || top + line.Before + line.Height <= Column + 0.001))
                {
                    top += isFirst ? 0 : line.Before;
                    Draw(_pages[^1], lines.Dequeue(), Left + column.Left, top);
                    top += line.Height;
                    isFirst = false;
                }

                reached = Math.Max(reached, top);
            }

            _taken = reached;
            if (!rest.Exists(static r => r.Lines.Count > 0))
            {
                return;
            }

            Turn();
        }
    }

    /// <summary>
    /// Lays short lines at the bottom of the last page, or of a new one when it has no room for them.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <param name="space">The least space above them.</param>
    public void LayAtBottom(IReadOnlyList<LaidLine> lines, double space)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var height = HeightOf(new Queue<LaidLine>(lines));
        if (_taken > 0 && _taken + space + height > Column)
        {
            Turn();
        }

        _taken = Math.Max(_taken, Column - height);
        LayColumns([new LaidColumn(0, lines)]);
    }

    /// <summary>
    /// Writes the number of every page but the first in the middle of its upper margin, once the pages are laid.
    /// </summary>
    public void NumberFromSecond()
    {
        for (var i = 1; i < _pages.Count; i++)
        {
            var number = breaker.Shape((i + 1).ToString(CultureInfo.InvariantCulture), TextStyle.None);
            Draw(_pages[i], new LaidLine(number, [], LineBreaker.BodySize, 0, Room, 0, TextAlignment.Center, KeepWithNext: false), Left, -30);
        }
    }

    /// <summary>
    /// Writes the organization at the top and the number at the bottom of every page, once the pages are counted.
    /// </summary>
    /// <param name="header">What stands at the top (empty: nothing).</param>
    public void Finish(string header)
    {
        var top = Cut(breaker.Shape(header, TextStyle.None));
        for (var i = 0; i < _pages.Count; i++)
        {
            var bottom = breaker.Shape(string.Create(CultureInfo.InvariantCulture, $"Сторінка {i + 1} з {_pages.Count}"), TextStyle.None);
            Draw(_pages[i], new LaidLine(top, [], MarginSize, 0, Room, 0, TextAlignment.Center, KeepWithNext: false), Left, -30);
            Draw(_pages[i], new LaidLine(bottom, [], MarginSize, 0, Room, 0, TextAlignment.Center, KeepWithNext: false), Left, Column + 18);
        }
    }

    /// <summary>
    /// Writes a number as PDF reads it.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>The digits.</returns>
    private static string N(double value) => Math.Round(value, 3).ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>
    /// Shortens a line to the width of the text.
    /// </summary>
    /// <param name="glyphs">The characters.</param>
    /// <returns>Those that fit.</returns>
    private static List<LaidGlyph> Cut(List<LaidGlyph> glyphs)
    {
        var count = glyphs.Count;
        var width = LineBreaker.Measure(glyphs, MarginSize);
        while (width > Room)
        {
            count--;
            width -= glyphs[count].Width * MarginSize / 1000;
        }

        return glyphs.GetRange(0, count);
    }

    /// <summary>
    /// Draws a line.
    /// </summary>
    /// <param name="page">What the page draws.</param>
    /// <param name="line">The line.</param>
    /// <param name="column">The left side of its column.</param>
    /// <param name="top">Its top, from the top of the text.</param>
    private static void Draw(StringBuilder page, LaidLine line, double column, double top)
    {
        // The letters of the font reach some 1.07 of the size up and 0.3 down: the baseline that leaves them in the line.
        var baseline = PageHeight - Edge - top - (line.Size * 1.08);
        var left = column + line.Left;
        if (line.Marker.Count > 0)
        {
            Draw(page, line.Marker, left - (line.Size / 2) - LineBreaker.Measure(line.Marker, line.Size), baseline, line.Size, 0);
        }

        var spare = line.Room - LineBreaker.Measure(line.Glyphs, line.Size);
        var spaces = line.Glyphs.Count(static g => g.IsSpace);
        var x = line.Alignment switch
        {
            TextAlignment.Center => left + (spare / 2),
            TextAlignment.Right => left + spare,
            _ => left,
        };
        Draw(page, line.Glyphs, x, baseline, line.Size, line.Alignment == TextAlignment.Justify && spaces > 0 && spare > 0 ? spare / spaces : 0);
    }

    /// <summary>
    /// Draws characters, those of one style together.
    /// </summary>
    /// <param name="page">The page to draw on.</param>
    /// <param name="glyphs">The characters.</param>
    /// <param name="x">Where they begin.</param>
    /// <param name="y">The line they stand on.</param>
    /// <param name="size">The size of the text.</param>
    /// <param name="stretch">How much wider every space is.</param>
    private static void Draw(StringBuilder page, IReadOnlyList<LaidGlyph> glyphs, double x, double y, double size, double stretch)
    {
        for (var at = 0; at < glyphs.Count;)
        {
            var style = glyphs[at].Style;
            var begin = x;
            _ = page.Append(CultureInfo.InvariantCulture, $"BT /{(style.HasFlag(TextStyle.Bold) ? "F2" : "F1")} {N(size)} Tf 1 0 {(style.HasFlag(TextStyle.Italic) ? N(Slant) : "0")} 1 {N(x)} {N(y)} Tm [<");
            for (; at < glyphs.Count && glyphs[at].Style == style; at++)
            {
                var glyph = glyphs[at];
                _ = page.Append(glyph.Number.ToString("X4", CultureInfo.InvariantCulture));
                x += glyph.Width * size / 1000;
                if (stretch > 0 && glyph.IsSpace)
                {
                    _ = page.Append(CultureInfo.InvariantCulture, $"> {N(-stretch * 1000 / size)} <");
                    x += stretch;
                }
            }

            _ = page.Append(">] TJ ET\n");
            if (style.HasFlag(TextStyle.Underline))
            {
                _ = page.Append(CultureInfo.InvariantCulture, $"{N(begin)} {N(y - (size * 0.14))} {N(x - begin)} {N(size * 0.06)} re f\n");
            }
        }
    }

    /// <summary>
    /// The height of the lines of a cell.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <returns>The height without the space above the first one.</returns>
    private static double HeightOf(Queue<LaidLine> lines) => lines.Count == 0 ? 0 : lines.Sum(static l => l.Before + l.Height) - lines.Peek().Before;

    /// <summary>
    /// Lays lines one under another.
    /// </summary>
    /// <param name="lines">The lines.</param>
    private void Lay(List<LaidLine> lines)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];

            // A heading takes the beginning of what follows it to the same page.
            var after = line.KeepWithNext ? 2 * LineBreaker.BodySize * LaidLine.Leading : 0;
            if (_taken > 0 && _taken + line.Before + line.Height + after > Column)
            {
                Turn();
            }

            _taken += _taken > 0 ? line.Before : 0;
            Draw(_pages[^1], line, Left, _taken);
            _taken += line.Height;
        }
    }

    /// <summary>
    /// Begins a new page.
    /// </summary>
    private void Turn()
    {
        if (_pages.Count == MaxPages)
        {
            throw new DomainException(Texts.T("Текст документа не може займати більше {0} сторінок.", MaxPages));
        }

        _pages.Add(new StringBuilder());
        _taken = 0;
    }

    /// <summary>
    /// Lays a table: a row goes to the next page whole when it fits there, else it is divided between its lines.
    /// </summary>
    /// <param name="table">The table.</param>
    private void LayTable(TextTable table)
    {
        _taken += _taken > 0 ? TableSpace : 0;
        var width = Room / table.Columns;
        foreach (var row in table.Rows)
        {
            var cells = new List<(double Left, double Width, Queue<LaidLine> Lines)>();
            var column = 0;
            foreach (var cell in row)
            {
                var room = cell.Columns * width;
                cells.Add((Left + (column * width), room, new Queue<LaidLine>(cell.Content.SelectMany(p => breaker.Break(p, room - (2 * Padding), TableScale)))));
                column += cell.Columns;
            }

            // A row shorter than the others ends with empty cells.
            if (column < table.Columns)
            {
                cells.Add((Left + (column * width), (table.Columns - column) * width, new Queue<LaidLine>()));
            }

            LayRow(cells);
        }

        _taken += TableSpace;
    }

    /// <summary>
    /// Lays a row of a table.
    /// </summary>
    /// <param name="cells">The cells with their lines.</param>
    private void LayRow(List<(double Left, double Width, Queue<LaidLine> Lines)> cells)
    {
        const double Least = (LineBreaker.BodySize * TableScale * LaidLine.Leading) + (2 * Padding);
        var height = Math.Max(Least, cells.Max(static c => HeightOf(c.Lines)) + (2 * Padding));
        if (_taken + height > Column && _taken > 0 && (height <= Column || Column - _taken < 2 * Least))
        {
            Turn();
        }

        do
        {
            var space = Column - _taken;
            var part = Math.Min(space, Math.Max(Least, cells.Max(static c => HeightOf(c.Lines)) + (2 * Padding)));
            foreach (var (left, width, lines) in cells)
            {
                var top = _taken + Padding;
                var isFirst = true;
                while (lines.TryPeek(out var line) && (isFirst || top + line.Before + line.Height <= _taken + part - Padding + 0.001))
                {
                    top += isFirst ? 0 : line.Before;
                    Draw(_pages[^1], lines.Dequeue(), left + Padding, top);
                    top += line.Height;
                    isFirst = false;
                }

                _ = _pages[^1].Append(CultureInfo.InvariantCulture, $"0.5 w {N(left)} {N(PageHeight - Edge - _taken - part)} {N(width)} {N(part)} re S\n");
            }

            _taken += part;
            if (!cells.Exists(static c => c.Lines.Count > 0))
            {
                return;
            }

            Turn();
        }
        while (true);
    }
}
