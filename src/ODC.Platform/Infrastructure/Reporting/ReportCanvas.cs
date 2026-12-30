using System.Globalization;
using System.Text;
using ODC.Platform.Infrastructure.Pdf;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// What one page draws. Places are in points from the upper left corner of the page. In a file with a structure everything
/// drawn outside <see cref="Begin"/> and <see cref="End"/> is an artifact, which a program that reads the page aloud passes over.
/// </summary>
/// <param name="height">The height of the page.</param>
/// <param name="isTagged">Whether the file has a structure.</param>
internal sealed class ReportCanvas(double height, bool isTagged)
{
    /// <summary>
    /// How far the handles of a quarter of a circle stand from its ends, in its radius.
    /// </summary>
    private const double Curve = 0.5523;

    /// <summary>
    /// The operators so far.
    /// </summary>
    private readonly StringBuilder _content = new();

    /// <summary>
    /// The shade shapes and letters are filled with now.
    /// </summary>
    private ReportShade? _fill;

    /// <summary>
    /// The shade lines are drawn with now.
    /// </summary>
    private ReportShade? _stroke;

    /// <summary>
    /// The thickness of lines now.
    /// </summary>
    private double _thickness = -1;

    /// <summary>
    /// Whether a part of the structure or an artifact is open.
    /// </summary>
    private bool _isOpen;

    /// <summary>
    /// The operators, everything open closed.
    /// </summary>
    /// <returns>The content of the page.</returns>
    public byte[] Take()
    {
        End();
        return Encoding.ASCII.GetBytes(_content.ToString());
    }

    /// <summary>
    /// Begins a part of the structure.
    /// </summary>
    /// <param name="tag">What the part is.</param>
    /// <param name="number">Its number on the page.</param>
    public void Begin(string tag, int number)
    {
        End();
        _ = _content.Append(CultureInfo.InvariantCulture, $"/{tag} << /MCID {number} >> BDC\n");
        _isOpen = true;
    }

    /// <summary>
    /// Begins what is repeated on every page.
    /// </summary>
    /// <param name="kind"><c>Header</c> or <c>Footer</c>.</param>
    public void BeginEdge(string kind)
    {
        if (isTagged)
        {
            End();
            _ = _content.Append(CultureInfo.InvariantCulture, $"/Artifact << /Type /Pagination /Subtype /{kind} >> BDC\n");
            _isOpen = true;
        }
    }

    /// <summary>
    /// Ends what is open.
    /// </summary>
    public void End()
    {
        if (_isOpen)
        {
            _ = _content.Append("EMC\n");
            _isOpen = false;
        }
    }

    /// <summary>
    /// Draws a form shared by the pages.
    /// </summary>
    /// <param name="name">Its name among the resources of the page.</param>
    public void Form(string name) => _ = Open().Append(CultureInfo.InvariantCulture, $"/{name} Do\n");

    /// <summary>
    /// Draws a line of text.
    /// </summary>
    /// <param name="line">The line, all of one style.</param>
    /// <param name="left">The left side of its column.</param>
    /// <param name="top">Its top.</param>
    /// <param name="shade">The shade.</param>
    public void Text(LaidLine line, double left, double top, ReportShade shade)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (line.Glyphs.Count == 0)
        {
            return;
        }

        var spare = line.Room - LineBreaker.Measure(line.Glyphs, line.Size);
        var x = left + line.Left + line.Alignment switch
        {
            TextAlignment.Center => spare / 2,
            TextAlignment.Right => spare,
            _ => 0,
        };

        // The letters of the font reach some 1.07 of the size up and 0.3 down: the baseline that leaves them in the line.
        var y = height - top - (line.Size * 1.08);
        var font = line.Glyphs[0].Style.HasFlag(TextStyle.Bold) ? "F2" : "F1";
        _ = Open();
        Fill(shade);
        _ = _content.Append(CultureInfo.InvariantCulture, $"BT /{font} {line.Size:0.###} Tf 1 0 0 1 {x:0.##} {y:0.##} Tm <");
        foreach (var glyph in line.Glyphs)
        {
            _ = _content.Append(CultureInfo.InvariantCulture, $"{glyph.Number:X4}");
        }

        _ = _content.Append("> Tj ET\n");
    }

    /// <summary>
    /// Fills a rectangle.
    /// </summary>
    /// <param name="left">Its left side.</param>
    /// <param name="top">Its upper side.</param>
    /// <param name="width">Its width.</param>
    /// <param name="tall">Its height.</param>
    /// <param name="shade">The shade.</param>
    public void Rectangle(double left, double top, double width, double tall, ReportShade shade)
    {
        _ = Open();
        Fill(shade);
        _ = _content.Append(CultureInfo.InvariantCulture, $"{left:0.##} {height - top - tall:0.##} {width:0.##} {tall:0.##} re f\n");
    }

    /// <summary>
    /// Draws a rectangle with round corners.
    /// </summary>
    /// <param name="left">The left side.</param>
    /// <param name="top">The upper side.</param>
    /// <param name="width">The width.</param>
    /// <param name="tall">The height.</param>
    /// <param name="radius">The radius of the corners.</param>
    /// <param name="shade">The shade.</param>
    /// <param name="frame">How thick its frame is; nothing: it is filled.</param>
    public void Rounded(double left, double top, double width, double tall, double radius, ReportShade shade, double frame = 0)
    {
        _ = Open();
        if (frame > 0)
        {
            Stroke(shade, frame);
        }
        else
        {
            Fill(shade);
        }

        var bottom = height - top - tall;
        var right = left + width;
        var upper = height - top;
        var round = radius * (1 - Curve);
        _ = _content.Append(CultureInfo.InvariantCulture, $"{left + radius:0.##} {bottom:0.##} m {right - radius:0.##} {bottom:0.##} l ")
            .Append(CultureInfo.InvariantCulture, $"{right - round:0.##} {bottom:0.##} {right:0.##} {bottom + round:0.##} {right:0.##} {bottom + radius:0.##} c ")
            .Append(CultureInfo.InvariantCulture, $"{right:0.##} {upper - radius:0.##} l ")
            .Append(CultureInfo.InvariantCulture, $"{right:0.##} {upper - round:0.##} {right - round:0.##} {upper:0.##} {right - radius:0.##} {upper:0.##} c ")
            .Append(CultureInfo.InvariantCulture, $"{left + radius:0.##} {upper:0.##} l ")
            .Append(CultureInfo.InvariantCulture, $"{left + round:0.##} {upper:0.##} {left:0.##} {upper - round:0.##} {left:0.##} {upper - radius:0.##} c ")
            .Append(CultureInfo.InvariantCulture, $"{left:0.##} {bottom + radius:0.##} l ")
            .Append(CultureInfo.InvariantCulture, $"{left:0.##} {bottom + round:0.##} {left + round:0.##} {bottom:0.##} {left + radius:0.##} {bottom:0.##} c h {(frame > 0 ? "S" : "f")}\n");
    }

    /// <summary>
    /// Draws a horizontal hairline.
    /// </summary>
    /// <param name="left">Where it begins.</param>
    /// <param name="top">How far from the top it runs.</param>
    /// <param name="width">How long it is.</param>
    public void Hairline(double left, double top, double width)
    {
        _ = Open();
        Stroke(HouseStyle.Line, HouseStyle.Hairline);
        _ = _content.Append(CultureInfo.InvariantCulture, $"{left:0.##} {height - top:0.##} m {left + width:0.##} {height - top:0.##} l S\n");
    }

    /// <summary>
    /// Draws the mark of the cabinet: the letter in a black square with round corners.
    /// </summary>
    /// <param name="left">The left side of the square.</param>
    /// <param name="top">The upper side of the square.</param>
    /// <param name="size">The side of the square.</param>
    public void Mark(double left, double top, double size)
    {
        Rounded(left, top, size, size, size / 4, HouseStyle.Black);
        var (path, scale, x, baseline) = HouseStyle.Letter();
        var unit = size / HouseStyle.MarkGrid;
        _ = _content.Append(CultureInfo.InvariantCulture, $"q {HouseStyle.White.Grey} g {scale * unit:0.######} 0 0 {scale * unit:0.######} {left + (x * unit):0.###} {height - top - (baseline * unit):0.###} cm {path} f Q\n");
    }

    /// <summary>
    /// Draws the icon of a tone.
    /// </summary>
    /// <param name="tone">The tone.</param>
    /// <param name="left">The left side of its square.</param>
    /// <param name="top">The upper side of its square.</param>
    /// <param name="size">The side of its square.</param>
    public void Icon(ReportTone tone, double left, double top, double size)
    {
        var (path, isFilled) = HouseStyle.IconOf(tone);
        var unit = size / HouseStyle.IconGrid;
        var ink = isFilled ? $"{HouseStyle.Ink.Grey} g" : $"{HouseStyle.Ink.Grey} G 2 w 1 J 1 j";
        _ = Open().Append(CultureInfo.InvariantCulture, $"q {ink} {unit:0.####} 0 0 -{unit:0.####} {left:0.##} {height - top:0.##} cm {path} Q\n");
    }

    /// <summary>
    /// Draws the dark squares of a QR code.
    /// </summary>
    /// <param name="runs">The runs of dark squares: the row, the first column and the length.</param>
    /// <param name="count">How many squares a side has.</param>
    /// <param name="left">The left side of the code.</param>
    /// <param name="top">The upper side of the code.</param>
    /// <param name="size">The side of the code.</param>
    public void Squares(IEnumerable<(int Row, int Column, int Length)> runs, int count, double left, double top, double size)
    {
        ArgumentNullException.ThrowIfNull(runs);

        // The squares are filled by one operator, so no light seams appear between their rows.
        Fill(HouseStyle.Black);
        _ = _content.Append(CultureInfo.InvariantCulture, $"q {size / count:0.#####} 0 0 -{size / count:0.#####} {left:0.##} {height - top:0.##} cm");
        foreach (var (row, column, length) in runs)
        {
            _ = _content.Append(CultureInfo.InvariantCulture, $" {column} {row} {length} 1 re");
        }

        _ = _content.Append(" f Q\n");
    }

    /// <summary>
    /// Begins an artifact when the file has a structure and nothing is open.
    /// </summary>
    /// <returns>The operators.</returns>
    private StringBuilder Open()
    {
        if (isTagged && !_isOpen)
        {
            _ = _content.Append("/Artifact BMC\n");
            _isOpen = true;
        }

        return _content;
    }

    /// <summary>
    /// Chooses the shade of what is filled.
    /// </summary>
    /// <param name="shade">The shade.</param>
    private void Fill(ReportShade shade)
    {
        if (_fill != shade)
        {
            _fill = shade;
            _ = _content.Append(shade.Grey).Append(" g\n");
        }
    }

    /// <summary>
    /// Chooses the shade and the thickness of lines.
    /// </summary>
    /// <param name="shade">The shade of the lines.</param>
    /// <param name="thickness">The thickness.</param>
    private void Stroke(ReportShade shade, double thickness)
    {
        if (_stroke != shade)
        {
            _stroke = shade;
            _ = _content.Append(shade.Grey).Append(" G\n");
        }

        if (Math.Abs(_thickness - thickness) > 0.001)
        {
            _thickness = thickness;
            _ = _content.Append(CultureInfo.InvariantCulture, $"{thickness:0.##} w\n");
        }
    }
}
