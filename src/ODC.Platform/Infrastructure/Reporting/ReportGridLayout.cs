using System.Globalization;
using ODC.Platform.Infrastructure.Pdf;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// Lays a table: a black heading with white text at the top of every page it takes, hairlines between the rows, a row on one
/// page when it fits there.
/// </summary>
internal sealed class ReportGridLayout
{
    /// <summary>
    /// The pages.
    /// </summary>
    private readonly ReportPages _pages;

    /// <summary>
    /// The table.
    /// </summary>
    private readonly ReportGrid _grid;

    /// <summary>
    /// The size of the text.
    /// </summary>
    private readonly double _size;

    /// <summary>
    /// The left sides and the widths of the columns.
    /// </summary>
    private readonly List<(double Left, double Width)> _columns = [];

    /// <summary>
    /// The lines of the heading by the columns.
    /// </summary>
    private readonly List<List<LaidLine>> _heading = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="ReportGridLayout"/> class.
    /// </summary>
    /// <param name="pages">The pages.</param>
    /// <param name="grid">The table.</param>
    /// <param name="widths">How wide its columns want to be.</param>
    /// <param name="size">The size of the text.</param>
    public ReportGridLayout(ReportPages pages, ReportGrid grid, ReportColumnWidths widths, double size)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(widths);
        _pages = pages;
        _grid = grid;
        _size = size;
        var left = ReportPages.Left;
        foreach (var width in widths.Fit(pages.Room))
        {
            var column = grid.Columns[_columns.Count];
            _columns.Add((left, width));
            _heading.Add(Lines(column.Title, column.Kind, width, isBold: true));
            left += width;
        }
    }

    /// <summary>
    /// Gets the height of the heading with the first row: what goes to the next page together with a title above.
    /// </summary>
    public double Lead => HeadingHeight + Math.Min(RowHeight(_grid.Rows.Count > 0 ? _grid.Rows[0] : []), _pages.Column - HeadingHeight);

    /// <summary>
    /// Gets the height of the heading.
    /// </summary>
    private double HeadingHeight => _heading.Max(static lines => lines.Sum(static l => l.Height)) + (2 * HouseStyle.CellEdge) + 2;

    /// <summary>
    /// Lays the table.
    /// </summary>
    /// <param name="follower">The height that must stay on the page of the last row.</param>
    public void Lay(double follower)
    {
        var table = _pages.Element(null, "Table");
        _pages.Keep(Lead + (_grid.Rows.Count > 1 ? 0 : follower));
        _pages.Keep(Lead);
        LayHeading(_pages.Element(table, "TR"));
        if (_grid.Rows.Count == 0)
        {
            var cell = _pages.Element(_pages.Element(table, "TR"), "TD", string.Create(CultureInfo.InvariantCulture, $"/A << /O /Table /ColSpan {_columns.Count} >>"));
            var words = _pages.Break(Texts.T("Записів немає."), _size, _pages.Room - (2 * HouseStyle.CellSide));
            _pages.Lay([new ReportCell(ReportPages.Left + HouseStyle.CellSide, words.ConvertAll(line => new ReportLine(line, HouseStyle.Muted, cell)))], HouseStyle.CellEdge * 2, HouseStyle.CellEdge * 2, DrawLine);
            return;
        }

        _pages.Repeat(() => LayHeading(null), HeadingHeight);
        for (var i = 0; i < _grid.Rows.Count; i++)
        {
            if (follower > 0 && i > 0 && i == _grid.Rows.Count - 1)
            {
                _pages.Keep(RowHeight(_grid.Rows[i]) + follower);
            }

            LayRow(_grid.Rows[i], table);
        }

        _pages.Repeat(null);
    }

    /// <summary>
    /// Draws the hairline under a row.
    /// </summary>
    /// <param name="top">The top of the row.</param>
    /// <param name="height">Its height.</param>
    private void DrawLine(double top, double height) => _pages.Canvas.Hairline(ReportPages.Left, top + height, _pages.Room);

    /// <summary>
    /// Lays the heading.
    /// </summary>
    /// <param name="row">Its element (none when it is repeated: the heading is read once).</param>
    private void LayHeading(ReportNode? row)
    {
        var top = _pages.Place;
        var height = HeadingHeight;
        _pages.Canvas.Rectangle(ReportPages.Left, top, _pages.Room, height, HouseStyle.Black);
        for (var i = 0; i < _columns.Count; i++)
        {
            var cell = row is null ? null : _pages.Element(row, "TH", "/A << /O /Table /Scope /Column >>");

            // A short heading stands at the bottom beside one of several lines.
            var place = top + height - HouseStyle.CellEdge - 1 - _heading[i].Sum(static l => l.Height);
            _pages.Open(cell);
            foreach (var line in _heading[i])
            {
                _pages.Canvas.Text(line, _columns[i].Left + HouseStyle.CellSide, place, HouseStyle.White);
                place += line.Height;
            }
        }

        _pages.Close();
        _pages.Advance(height);
    }

    /// <summary>
    /// Lays a row.
    /// </summary>
    /// <param name="row">The values.</param>
    /// <param name="table">The element of the table.</param>
    private void LayRow(IReadOnlyList<object?> row, ReportNode? table)
    {
        var element = table is null ? null : _pages.Element(table, "TR");
        var cells = new List<ReportCell>(_columns.Count);
        for (var i = 0; i < _columns.Count; i++)
        {
            var cell = element is null ? null : _pages.Element(element, "TD");
            var lines = Lines(ReportCells.Text(ReportCells.At(row, i)), _grid.Columns[i].Kind, _columns[i].Width);
            cells.Add(new ReportCell(_columns[i].Left + HouseStyle.CellSide, lines.ConvertAll(line => new ReportLine(line, HouseStyle.Ink, cell))));
        }

        _pages.Lay(cells, HouseStyle.CellEdge, HouseStyle.CellEdge, DrawLine);
    }

    /// <summary>
    /// The height of a row.
    /// </summary>
    /// <param name="row">The values.</param>
    /// <returns>The height in points.</returns>
    private double RowHeight(IReadOnlyList<object?> row)
    {
        var tallest = _size * LaidLine.Leading;
        for (var i = 0; i < _columns.Count; i++)
        {
            tallest = Math.Max(tallest, Lines(ReportCells.Text(ReportCells.At(row, i)), _grid.Columns[i].Kind, _columns[i].Width).Sum(static l => l.Height));
        }

        return tallest + (2 * HouseStyle.CellEdge);
    }

    /// <summary>
    /// Breaks the text of a cell.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="kind">The kind of its column.</param>
    /// <param name="width">The width of its column.</param>
    /// <param name="isBold">Whether it is bold.</param>
    /// <returns>The lines.</returns>
    private List<LaidLine> Lines(string text, ReportColumnKind kind, double width, bool isBold = false)
        => _pages.Break(text, _size, width - (2 * HouseStyle.CellSide), isBold, ReportCells.IsNumeric(kind) ? TextAlignment.Right : TextAlignment.Left);
}
