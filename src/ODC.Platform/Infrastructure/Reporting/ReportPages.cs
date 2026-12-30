using System.Globalization;
using ODC.Platform.Infrastructure.Pdf;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// The pages of a PDF: their head and foot, the place where the next part goes and the turning of a page. A page is written
/// into the file as soon as it is full; only its foot waits until the pages are counted.
/// </summary>
internal sealed class ReportPages
{
    /// <summary>
    /// The most pages of a file.
    /// </summary>
    public const int MaxPages = 2_000;

    /// <summary>
    /// The difference of two places that is a matter of rounding.
    /// </summary>
    private const double Rounding = 0.01;

    /// <summary>
    /// The least part of a divided row worth beginning at the bottom of a page.
    /// </summary>
    private const double LeastPart = 60;

    /// <summary>
    /// The name of the shared head among the resources of a page.
    /// </summary>
    private const string Head = "Hd";

    /// <summary>
    /// The file.
    /// </summary>
    private readonly PdfFileWriter _pdf;

    /// <summary>
    /// Breaks the texts into lines.
    /// </summary>
    private readonly LineBreaker _breaker;

    /// <summary>
    /// The structure of the file (none: a file too long for one).
    /// </summary>
    private readonly ReportStructure? _structure;

    /// <summary>
    /// Stops the work.
    /// </summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>
    /// The numbers of what the finished pages draw.
    /// </summary>
    private readonly List<int> _contents = [];

    /// <summary>
    /// What is drawn at the top of every new page: the heading of a table that goes on.
    /// </summary>
    private Action? _repeated;

    /// <summary>
    /// The height of what is repeated.
    /// </summary>
    private double _repeatedHeight;

    /// <summary>
    /// Where the content of this page begins, under what is repeated.
    /// </summary>
    private double _start;

    /// <summary>
    /// The element whose part is being drawn.
    /// </summary>
    private ReportNode? _node;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReportPages"/> class with its first page begun.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="breaker">Breaks the texts into lines.</param>
    /// <param name="isLandscape">Whether the pages lie on their longer side.</param>
    /// <param name="structure">The structure of the file, if it has one.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public ReportPages(PdfFileWriter pdf, LineBreaker breaker, bool isLandscape, ReportStructure? structure, CancellationToken cancellationToken)
    {
        _pdf = pdf;
        _breaker = breaker;
        _structure = structure;
        _cancellationToken = cancellationToken;
        IsLandscape = isLandscape;
        Canvas = Begin();
    }

    /// <summary>
    /// Gets the left side of the content.
    /// </summary>
    public static double Left => HouseStyle.Side;

    /// <summary>
    /// Gets a value indicating whether the pages lie on their longer side.
    /// </summary>
    public bool IsLandscape { get; }

    /// <summary>
    /// Gets what the current page draws.
    /// </summary>
    public ReportCanvas Canvas { get; private set; }

    /// <summary>
    /// Gets how far from the top of the page the next part goes.
    /// </summary>
    public double Place { get; private set; }

    /// <summary>
    /// Gets the width of the content.
    /// </summary>
    public double Room => RoomOf(IsLandscape);

    /// <summary>
    /// Gets the height a part that is alone on a page may take.
    /// </summary>
    public double Column => Bottom - HouseStyle.BodyTop - _repeatedHeight;

    /// <summary>
    /// Gets the width of a page.
    /// </summary>
    private double Width => IsLandscape ? HouseStyle.PageLong : HouseStyle.PageShort;

    /// <summary>
    /// Gets the height of a page.
    /// </summary>
    private double Height => IsLandscape ? HouseStyle.PageShort : HouseStyle.PageLong;

    /// <summary>
    /// Gets where the content of a page ends.
    /// </summary>
    private double Bottom => Height - HouseStyle.Foot;

    /// <summary>
    /// Gets a value indicating whether nothing is on the page yet.
    /// </summary>
    private bool IsFresh => Place <= _start + Rounding;

    /// <summary>
    /// The width of the content of a page.
    /// </summary>
    /// <param name="isLandscape">Whether the page lies on its longer side.</param>
    /// <returns>The width in points.</returns>
    public static double RoomOf(bool isLandscape) => (isLandscape ? HouseStyle.PageLong : HouseStyle.PageShort) - (2 * HouseStyle.Side);

    /// <summary>
    /// Adds an element to the structure.
    /// </summary>
    /// <param name="parent">What it stands in (none: the file itself).</param>
    /// <param name="tag">What it is.</param>
    /// <param name="entries">More entries of its dictionary.</param>
    /// <returns>The element, or <see langword="null"/> in a file without a structure.</returns>
    public ReportNode? Element(ReportNode? parent, string tag, string entries = "")
    {
        if (_structure is null)
        {
            return null;
        }

        var node = new ReportNode(tag, entries);
        (parent ?? _structure.Root).Children.Add(node);
        return node;
    }

    /// <summary>
    /// Breaks a text into lines.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="size">The size.</param>
    /// <param name="room">The width of the column.</param>
    /// <param name="isBold">Whether it is bold.</param>
    /// <param name="alignment">Where the lines stand.</param>
    /// <returns>The lines, one at least.</returns>
    public List<LaidLine> Break(string text, double size, double room, bool isBold = false, TextAlignment alignment = TextAlignment.Left)
    {
        ArgumentNullException.ThrowIfNull(text);

        // Half of a surrogate pair in a name somebody typed would stop the composition of accents, and with it the whole file.
        var span = new TextSpan(ReportCells.Printable(text, int.MaxValue).Replace('\t', ' '), isBold ? TextStyle.Bold : TextStyle.None);
        return _breaker.Break(new TextParagraph([span], alignment, 0, 0, null), Math.Max(room, size), size / LineBreaker.BodySize);
    }

    /// <summary>
    /// Leaves a space before the next part; none at the top of a page.
    /// </summary>
    /// <param name="space">The space.</param>
    public void Skip(double space) => Place += IsFresh ? 0 : space;

    /// <summary>
    /// Moves on, whatever was drawn.
    /// </summary>
    /// <param name="space">How far.</param>
    public void Advance(double space) => Place += space;

    /// <summary>
    /// Turns the page when a part does not fit under what is on it and does fit on a page of its own.
    /// </summary>
    /// <param name="height">The height of the part.</param>
    public void Keep(double height)
    {
        if (!IsFresh && Place + height > Bottom + Rounding && height <= Column + Rounding)
        {
            Turn();
        }
    }

    /// <summary>
    /// Has something drawn at the top of every page begun from now on.
    /// </summary>
    /// <param name="draw">Draws it from <see cref="Place"/> on (none: nothing is repeated any more).</param>
    /// <param name="height">Its height.</param>
    public void Repeat(Action? draw, double height = 0)
    {
        _repeated = draw;
        _repeatedHeight = draw is null ? 0 : height;
    }

    /// <summary>
    /// Lays columns side by side. They go to the next page together when they fit there, else they are divided between their
    /// lines.
    /// </summary>
    /// <param name="cells">The columns.</param>
    /// <param name="above">The space above them.</param>
    /// <param name="below">The space below them.</param>
    /// <param name="frame">Draws what lies under the text of a part: it is given the top and the height.</param>
    public void Lay(IReadOnlyList<ReportCell> cells, double above = 0, double below = 0, Action<double, double>? frame = null)
    {
        ArgumentNullException.ThrowIfNull(cells);
        var height = above + cells.Max(static c => c.Height) + below;
        if (!IsFresh && Place + height > Bottom + Rounding && (height <= Column + Rounding || Bottom - Place < LeastPart))
        {
            Turn();
        }

        if (Place + height <= Bottom + Rounding)
        {
            frame?.Invoke(Place, height);
            foreach (var cell in cells)
            {
                Draw(cell.Lines, cell.Left, Place + above);
            }

            Close();
            Place += height;
            return;
        }

        var rest = cells.Select(static c => (c.Left, Lines: new Queue<ReportLine>(c.Lines))).ToList();
        while (true)
        {
            var parts = rest.ConvertAll(r => new ReportCell(r.Left, Take(r.Lines, Bottom - Place - above - below)));
            var part = above + parts.Max(static p => p.Height) + below;
            frame?.Invoke(Place, part);
            parts.ForEach(p => Draw(p.Lines, p.Left, Place + above));
            Close();
            Place += part;
            if (rest.TrueForAll(static r => r.Lines.Count == 0))
            {
                return;
            }

            Turn();
        }
    }

    /// <summary>
    /// Lays lines one under another over as many pages as they take.
    /// </summary>
    /// <param name="lines">The lines.</param>
    public void Flow(IReadOnlyList<ReportLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        const int Together = 4;
        if (lines.Count <= Together)
        {
            Lay([new ReportCell(Left, lines)]);
            return;
        }

        // Two lines at least begin and end the text on a page.
        for (var i = 0; i < lines.Count;)
        {
            var count = i == 0 || i == lines.Count - 2 ? 2 : 1;
            Lay([new ReportCell(Left, [.. lines.Skip(i).Take(count)])]);
            i += count;
        }
    }

    /// <summary>
    /// Begins drawing a part of an element of the structure; without one it is an artifact.
    /// </summary>
    /// <param name="node">The element.</param>
    public void Open(ReportNode? node)
    {
        if (ReferenceEquals(node, _node))
        {
            return;
        }

        Canvas.End();
        _node = node;
        if (node is not null && _structure is not null)
        {
            Canvas.Begin(node.Tag, _structure.Take(node, _contents.Count));
        }
    }

    /// <summary>
    /// Ends the part.
    /// </summary>
    public void Close() => Open(null);

    /// <summary>
    /// Writes what is left: the last page, the head shared by all of them and their feet.
    /// </summary>
    /// <param name="origin">Where the file comes from.</param>
    /// <returns>The numbers of the objects of the pages and of their tree, and those of the fonts to be written.</returns>
    public (IReadOnlyList<int> Pages, int Tree, int Fonts) Finish(ReportOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(origin);
        _contents.Add(_pdf.AddStream(Canvas.Take()));
        var fonts = _pdf.Reserve();
        var head = _pdf.AddStream(DrawHead(origin), string.Create(CultureInfo.InvariantCulture, $"/Type /XObject /Subtype /Form /BBox [0 0 {Width} {Height}] /Resources << /Font {fonts} 0 R >>"));
        var resources = _pdf.Add(string.Create(CultureInfo.InvariantCulture, $"<< /Font {fonts} 0 R /XObject << /{Head} {head} 0 R >> >>"));
        var tree = _pdf.Reserve();
        var pages = new List<int>(_contents.Count);
        var made = Cut(MadeBy(origin), Room - 100);
        for (var i = 0; i < _contents.Count; i++)
        {
            var foot = _pdf.AddStream(DrawFoot(made, i + 1));
            var tags = _structure is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" /StructParents {i} /Tabs /S");
            pages.Add(_pdf.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"<< /Type /Page /Parent {tree} 0 R /MediaBox [0 0 {Width} {Height}] /Resources {resources} 0 R /Contents [{_contents[i]} 0 R {foot} 0 R]{tags} >>")));
        }

        _pdf.Set(tree, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Count {pages.Count} /Kids [{string.Join(' ', pages.Select(static n => $"{n} 0 R"))}] >>"));
        return (pages, tree, fonts);
    }

    /// <summary>
    /// The words about when and by whom a file was made.
    /// </summary>
    /// <param name="origin">Where the file comes from.</param>
    /// <returns>The words.</returns>
    private static string MadeBy(ReportOrigin origin)
    {
        var local = TimeZoneInfo.ConvertTime(origin.Moment, KyivTime.Zone);
        var made = Texts.T("Сформовано {0} за Києвом", $"{ReportValues.Day(origin.Moment)} {local.ToString("HH:mm", CultureInfo.InvariantCulture)}");
        return string.IsNullOrWhiteSpace(origin.Person) ? made : $"{made} · {origin.Person}";
    }

    /// <summary>
    /// Takes the lines that fit.
    /// </summary>
    /// <param name="lines">The lines left.</param>
    /// <param name="room">The height.</param>
    /// <returns>The lines, one at least while there are any.</returns>
    private static List<ReportLine> Take(Queue<ReportLine> lines, double room)
    {
        var taken = new List<ReportLine>();
        var height = 0d;
        while (lines.TryPeek(out var line))
        {
            var next = height + (taken.Count == 0 ? 0 : line.Before) + line.Line.Height;
            if (taken.Count > 0 && next > room + Rounding)
            {
                break;
            }

            taken.Add(lines.Dequeue());
            height = next;
        }

        return taken;
    }

    /// <summary>
    /// The text of a line.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The characters.</returns>
    private static string TextOf(LaidLine line) => string.Concat(line.Glyphs.Select(static g => char.ConvertFromUtf32(g.CodePoint)));

    /// <summary>
    /// Begins a page.
    /// </summary>
    /// <returns>What it draws.</returns>
    private ReportCanvas Begin()
    {
        var canvas = new ReportCanvas(Height, _structure is not null);
        canvas.BeginEdge("Header");
        canvas.Form(Head);
        canvas.End();
        Place = HouseStyle.BodyTop;
        _start = Place;
        return canvas;
    }

    /// <summary>
    /// Writes the page and begins the next one.
    /// </summary>
    private void Turn()
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (_contents.Count + 1 == MaxPages)
        {
            throw new ReportTooLongException();
        }

        Close();
        _contents.Add(_pdf.AddStream(Canvas.Take()));
        Canvas = Begin();
        _repeated?.Invoke();
        _start = Place;
    }

    /// <summary>
    /// Draws lines one under another.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <param name="left">The left side of their column.</param>
    /// <param name="top">The top of the first one.</param>
    private void Draw(IReadOnlyList<ReportLine> lines, double left, double top)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var (line, shade, node, before) = lines[i];
            top += i == 0 ? 0 : before;
            if (line.Glyphs.Count > 0)
            {
                Open(node);
                Canvas.Text(line, left, top, shade);
            }

            top += line.Height;
        }
    }

    /// <summary>
    /// Draws the head of the pages: the mark, the name of the cabinet, the organization and the line under them.
    /// </summary>
    /// <param name="origin">Where the file comes from.</param>
    /// <returns>The content.</returns>
    private byte[] DrawHead(ReportOrigin origin)
    {
        const double Leading = 1.25;
        var canvas = new ReportCanvas(Height, isTagged: false);
        canvas.Mark(Left, HouseStyle.HeadTop, HouseStyle.MarkSize);

        // The name takes two lines: its last word goes under the others.
        var whole = Break(HouseStyle.CabinetName, HouseStyle.EdgeSize, double.MaxValue, isBold: true)[0];
        var name = Break(HouseStyle.CabinetName, HouseStyle.EdgeSize, LineBreaker.Measure(whole.Glyphs, whole.Size) * 0.8, isBold: true);
        DrawBeside(name, Left + HouseStyle.MarkSize + 8);
        if (!string.IsNullOrWhiteSpace(origin.Organization))
        {
            var room = Room * 0.55;
            var organization = Break(origin.Organization, HouseStyle.EdgeSize, room, alignment: TextAlignment.Right);
            DrawBeside(organization.Count <= 3 ? organization : [.. organization.Take(2), Cut(string.Join(' ', organization.Skip(2).Select(TextOf)), room) with { Alignment = TextAlignment.Right }], Left + Room - room);
        }

        canvas.Hairline(Left, HouseStyle.HeadLine, Room);
        return canvas.Take();

        void DrawBeside(IReadOnlyList<LaidLine> lines, double left)
        {
            var step = HouseStyle.EdgeSize * Leading;
            var top = HouseStyle.HeadTop + ((HouseStyle.MarkSize - (lines.Count * step)) / 2);
            for (var i = 0; i < lines.Count; i++)
            {
                canvas.Text(lines[i], left, top + (i * step), HouseStyle.Ink);
            }
        }
    }

    /// <summary>
    /// Draws the foot of a page.
    /// </summary>
    /// <param name="made">When and by whom the file was made.</param>
    /// <param name="number">The number of the page.</param>
    /// <returns>The content.</returns>
    private byte[] DrawFoot(LaidLine made, int number)
    {
        var canvas = new ReportCanvas(Height, _structure is not null);
        var top = Bottom + 12;
        canvas.BeginEdge("Footer");
        canvas.Hairline(Left, top, Room);
        canvas.Text(made, Left, top + 6, HouseStyle.Muted);
        canvas.Text(Break(Texts.T("Сторінка {0} з {1}", number, _contents.Count), HouseStyle.EdgeSize, Room, alignment: TextAlignment.Right)[0], Left, top + 6, HouseStyle.Muted);
        return canvas.Take();
    }

    /// <summary>
    /// Shortens a text to one line.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="room">The width of the line.</param>
    /// <returns>The line, with an ellipsis when something was left out.</returns>
    private LaidLine Cut(string text, double room)
    {
        var lines = Break(text, HouseStyle.EdgeSize, room);
        return lines.Count == 1 ? lines[0] : Break($"{TextOf(Break(text, HouseStyle.EdgeSize, room - HouseStyle.EdgeSize)[0])}…", HouseStyle.EdgeSize, room)[0];
    }
}
