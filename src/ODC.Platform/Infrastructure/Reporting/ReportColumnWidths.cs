using ODC.Platform.Infrastructure.Pdf;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// How wide the columns of a table are on paper: a number, a day and a code as wide as they are, a text by what most of its
/// cells need and by the weight of its column.
/// </summary>
internal sealed class ReportColumnWidths
{
    /// <summary>
    /// The widest a code may ask for: a longer one is broken.
    /// </summary>
    private const double WidestCode = 170;

    /// <summary>
    /// The least width of a code that takes several lines anyway (a checksum, the number of a certificate).
    /// </summary>
    private const double BrokenCode = 90;

    /// <summary>
    /// The longest word of a text that keeps its column from being narrower.
    /// </summary>
    private const double WidestWord = 90;

    /// <summary>
    /// The widest a text of the usual weight may ask for.
    /// </summary>
    private const double WidestText = 210;

    /// <summary>
    /// How much more than the narrow side of a page the columns may ask for before the page is turned on its longer side.
    /// </summary>
    private const double Tolerance = 1.15;

    /// <summary>
    /// How much more than their least widths the columns take in a table that reads well.
    /// </summary>
    private const double Ease = 1.1;

    /// <summary>
    /// The columns: the least width, the width they ask for and their share of what is left.
    /// </summary>
    private readonly List<(double Least, double Wanted, double Share)> _columns;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReportColumnWidths"/> class.
    /// </summary>
    /// <param name="columns">The columns.</param>
    /// <param name="rows">The rows.</param>
    /// <param name="breaker">Measures the texts.</param>
    /// <param name="size">The size of the text.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public ReportColumnWidths(IReadOnlyList<ReportColumn> columns, IReadOnlyList<IReadOnlyList<object?>> rows, LineBreaker breaker, double size, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(breaker);
        var sample = ReportCells.Sample(rows).ToList();
        var characters = new Dictionary<char, double>();
        var widest = ReportCells.Widest(columns, rows, line => line.Sum(CharacterWidth), cancellationToken);
        _columns = columns.Select((column, index) => Measure(column, [.. sample.Select(row => ReportCells.Text(ReportCells.At(row, index))), widest[index]], breaker, size)).ToList();

        // Each character is measured once: a list may have a million rows.
        double CharacterWidth(char character)
        {
            if (!characters.TryGetValue(character, out var width))
            {
                width = char.IsSurrogate(character) ? size : WidthOf(character.ToString(), breaker, size, TextStyle.None);
                characters[character] = width;
            }

            return width;
        }
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ReportColumnWidths"/> class with some columns of another one.
    /// </summary>
    /// <param name="columns">The widths of the columns.</param>
    private ReportColumnWidths(List<(double Least, double Wanted, double Share)> columns) => _columns = columns;

    /// <summary>
    /// Gets a value indicating whether the table needs the longer side of a page.
    /// </summary>
    public bool NeedsLandscape => _columns.Sum(static c => c.Least) > ReportPages.RoomOf(isLandscape: false)
        || _columns.Sum(static c => c.Wanted) > ReportPages.RoomOf(isLandscape: false) * Tolerance;

    /// <summary>
    /// Gets a value indicating whether the longer side of a page has room for every column without breaking its words.
    /// </summary>
    public bool FitsPage => _columns.Sum(static c => c.Least) * Ease <= ReportPages.RoomOf(isLandscape: true);

    /// <summary>
    /// The widths without a column.
    /// </summary>
    /// <param name="index">The place of the column.</param>
    /// <returns>The widths of the others.</returns>
    public ReportColumnWidths Without(int index) => new([.. _columns.Where((_, i) => i != index)]);

    /// <summary>
    /// Divides the width of a page among the columns.
    /// </summary>
    /// <param name="room">The width.</param>
    /// <returns>The widths, which take all of it.</returns>
    public IReadOnlyList<double> Fit(double room)
    {
        var least = _columns.Sum(static c => c.Least);
        var wanted = _columns.Sum(static c => c.Wanted);
        if (wanted <= room)
        {
            var shares = _columns.Sum(static c => c.Share);
            return _columns.ConvertAll(c => c.Wanted + ((room - wanted) * (shares > 0 ? c.Share / shares : c.Wanted / wanted)));
        }

        // The texts give way first: a number, a day with its time and a code stay in one line as long as every text keeps its
        // least width.
        var certain = _columns.Sum(static c => c.Share > 0 ? c.Least : c.Wanted);
        if (certain <= room)
        {
            return _columns.ConvertAll(c => c.Share > 0 ? c.Least + ((c.Wanted - c.Least) * (room - certain) / (wanted - certain)) : c.Wanted);
        }

        // Every column gets its least width and a part of what it asked for beyond that.
        return least <= room
            ? _columns.ConvertAll(c => c.Least + ((c.Wanted - c.Least) * (room - least) / (wanted - least)))
            : _columns.ConvertAll(c => c.Least * room / least);
    }

    /// <summary>
    /// Measures a column.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <param name="values">Some of its values.</param>
    /// <param name="breaker">Measures the texts.</param>
    /// <param name="size">The size of the text.</param>
    /// <returns>The widths with the space at the sides of a cell.</returns>
    private static (double Least, double Wanted, double Share) Measure(ReportColumn column, List<string> values, LineBreaker breaker, double size)
    {
        const double Sides = 2 * HouseStyle.CellSide;
        var weight = column.Weight > 0 ? column.Weight : 1;
        var heading = LongestWord(column.Title, breaker, size, TextStyle.Bold);
        var widths = values.ConvertAll(value => value.Split('\n').Max(line => WidthOf(line, breaker, size, TextStyle.None)));
        if (column.Kind == ReportColumnKind.Text)
        {
            // Most of the texts fit in a line; the longest tenth takes several.
            widths.Sort();
            var usual = widths.Count == 0 ? 0 : widths[(widths.Count - 1) * 9 / 10];
            var word = values.Select(value => LongestWord(value, breaker, size, TextStyle.None)).DefaultIfEmpty(0).Max();
            var narrow = Math.Max(heading, Math.Min(word, WidestWord));
            return (narrow + Sides, Math.Max(narrow, Math.Min(usual, WidestText) * weight) + Sides, weight * Math.Max(narrow, Math.Min(usual, WidestText)));
        }

        var longest = widths.DefaultIfEmpty(0).Max();
        var widest = Math.Min(longest, WidestCode);
        var least = Math.Max(heading, longest > WidestCode ? BrokenCode : widest);
        if (column.Kind == ReportColumnKind.Moment)
        {
            // The time may go under the day.
            least = Math.Max(heading, values.Select(value => LongestWord(value, breaker, size, TextStyle.None)).DefaultIfEmpty(0).Max());
        }

        return (least + Sides, Math.Max(heading, widest) + Sides, 0);
    }

    /// <summary>
    /// The width of the longest word of a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="breaker">Measures the text.</param>
    /// <param name="size">The size of the text.</param>
    /// <param name="style">The style.</param>
    /// <returns>The width in points.</returns>
    private static double LongestWord(string text, LineBreaker breaker, double size, TextStyle style)
        => text.Split([' ', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries).Select(word => WidthOf(word, breaker, size, style)).DefaultIfEmpty(0).Max();

    /// <summary>
    /// The width of a text, a little more than it is, so that rounding never breaks it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="breaker">Measures it.</param>
    /// <param name="size">The size of the text.</param>
    /// <param name="style">The style.</param>
    /// <returns>The width in points.</returns>
    private static double WidthOf(string text, LineBreaker breaker, double size, TextStyle style)
        => LineBreaker.Measure(breaker.Shape(ReportCells.Printable(text, int.MaxValue), style), size) + 0.1;
}
