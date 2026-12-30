using System.Globalization;
using System.Text;
using ODC.Platform.Infrastructure.Pdf;
using QRCoder;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// Lays the parts of a sheet other than tables: the title, the panel with the facts, headings, texts, records and codes.
/// </summary>
/// <param name="pages">The pages.</param>
internal sealed class ReportSheetLayout(ReportPages pages)
{
    /// <summary>
    /// The space between the side of the panel and the facts.
    /// </summary>
    private const double PanelEdge = 11;

    /// <summary>
    /// The space between two columns of facts.
    /// </summary>
    private const double PanelGap = 18;

    /// <summary>
    /// The space between two rows of facts.
    /// </summary>
    private const double PanelStep = 7;

    /// <summary>
    /// The space above and below a fact of a record.
    /// </summary>
    private const double FactEdge = 1.5;

    /// <summary>
    /// The least height of what follows a heading on its page.
    /// </summary>
    private const double LeastFollower = 40;

    /// <summary>
    /// Whether a heading was laid: the titles of records then stand a level lower.
    /// </summary>
    private bool _hasHeading;

    /// <summary>
    /// Lays the title of the file.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="subject">What the file is about.</param>
    /// <param name="mark">The word of a sheet that is no longer in force.</param>
    public void LayTitle(string title, string? subject, string? mark)
    {
        // The title is read before the mark beside it.
        var heading = pages.Element(null, "H1");
        var room = pages.Room;
        if (!string.IsNullOrWhiteSpace(mark))
        {
            room -= DrawMark(mark) + PanelGap;
        }

        pages.Lay([new ReportCell(ReportPages.Left, Lines(title, HouseStyle.TitleSize, room, HouseStyle.Ink, heading, isBold: true))]);
        if (!string.IsNullOrWhiteSpace(subject))
        {
            pages.Advance(2);
            pages.Flow(Lines(subject, HouseStyle.SubjectSize, room, HouseStyle.Ink, pages.Element(null, "P")));
        }
    }

    /// <summary>
    /// The height of a paragraph.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="isMuted">Whether it is an explanation.</param>
    /// <returns>The height in points.</returns>
    public double HeightOf(string text, bool isMuted)
        => pages.Break(text, isMuted ? HouseStyle.SmallSize : HouseStyle.BodySize, pages.Room).Sum(static line => line.Height);

    /// <summary>
    /// Prepares the panel with facts: a small name over each value, in two columns, or in three on a wide page.
    /// </summary>
    /// <param name="facts">The facts.</param>
    /// <returns>The part.</returns>
    public ReportPiece Facts(IReadOnlyList<ReportFact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Count == 0)
        {
            return ReportPiece.Nothing;
        }

        var count = Math.Min(facts.Count, pages.IsLandscape ? 3 : 2);
        var width = (pages.Room - (2 * PanelEdge) - ((count - 1) * PanelGap)) / count;
        var list = pages.Element(null, "L");
        var rows = facts.Chunk(count).Select(row => row.Select((fact, column) =>
        {
            var left = ReportPages.Left + PanelEdge + (column * (width + PanelGap));
            var item = list is null ? null : pages.Element(list, "LI");
            var name = item is null ? null : pages.Element(item, "Lbl");
            var value = item is null ? null : pages.Element(item, "LBody");
            return new ReportCell(left, [.. Lines(fact.Name, HouseStyle.EdgeSize, width, HouseStyle.Muted, name), .. Lines(fact.Value, HouseStyle.GridSize + 0.5, width, HouseStyle.Ink, value)]);
        }).ToList()).ToList();
        var height = (2 * PanelEdge) + rows.Sum(static row => row.Max(static c => c.Height)) + ((rows.Count - 1) * PanelStep);
        return new ReportPiece(Math.Min(height, LeastFollower), follower => LayPanel(rows, height, follower));
    }

    /// <summary>
    /// Prepares a heading, which goes to the next page with what follows it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The part.</returns>
    public ReportPiece Heading(string text)
    {
        var node = pages.Element(null, "H2");
        var lines = Lines(text, HouseStyle.HeadingSize, pages.Room, HouseStyle.Ink, node, isBold: true);
        var height = ReportCell.HeightOf(lines);
        _hasHeading = true;
        return new ReportPiece(height + HouseStyle.Gap, follower =>
        {
            pages.Skip(4);
            pages.Keep(height + HouseStyle.Gap + follower);
            pages.Lay([new ReportCell(ReportPages.Left, lines)]);
        });
    }

    /// <summary>
    /// Prepares a paragraph.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="isMuted">Whether it is an explanation.</param>
    /// <returns>The part.</returns>
    public ReportPiece Text(string text, bool isMuted)
    {
        var node = pages.Element(null, "P");
        var lines = Lines(text, isMuted ? HouseStyle.SmallSize : HouseStyle.BodySize, pages.Room, isMuted ? HouseStyle.Muted : HouseStyle.Ink, node);
        return new ReportPiece(Math.Min(ReportCell.HeightOf(lines), LeastFollower), follower =>
        {
            if (follower > 0)
            {
                pages.Keep(ReportCell.HeightOf(lines) + follower);
            }

            pages.Flow(lines);
        });
    }

    /// <summary>
    /// Prepares a record: a title with its mark and what is known, on one page when it fits.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <returns>The part.</returns>
    public ReportPiece Record(ReportRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        const double Above = 9;
        const double Below = 3;
        var section = pages.Element(null, "Sect");
        var icon = HouseStyle.IconSize + 5;
        var statusRoom = pages.Room * 0.34;
        var titleNode = Inside(section, _hasHeading ? "H3" : "H2");
        var status = string.IsNullOrWhiteSpace(record.Status) ? [] : Lines(record.Status, HouseStyle.GridSize, statusRoom, HouseStyle.Ink, Inside(section, "P"), isBold: true);
        var statusWidth = status.Count == 0 ? 0 : status.Max(static l => LineBreaker.Measure(l.Line.Glyphs, l.Line.Size)) + icon;

        // Without a word of its own the icon stands before the title.
        var isBeforeTitle = status.Count == 0 && record.Tone != ReportTone.Neutral;
        var titleLeft = ReportPages.Left + (isBeforeTitle ? icon : 0);
        var titleRoom = pages.Room - (titleLeft - ReportPages.Left) - (statusWidth > 0 ? statusWidth + PanelGap : 0);
        var title = Lines(record.Title, HouseStyle.BodySize + 0.5, titleRoom, HouseStyle.Ink, titleNode, isBold: true);
        var statusLeft = ReportPages.Left + pages.Room - statusWidth;
        List<ReportCell> head = [new ReportCell(titleLeft, title)];
        if (status.Count > 0)
        {
            head.Add(new ReportCell(statusLeft + icon, status));
        }

        var facts = FactRows(record.Facts, section);
        var height = Above + head.Max(static c => c.Height) + Below + facts.Sum(static row => row.Max(static c => c.Height) + (2 * FactEdge));
        return new ReportPiece(height <= pages.Column ? height : LeastFollower, follower =>
        {
            pages.Keep(height + follower);
            pages.Keep(height);
            pages.Lay(head, Above, Below, (top, _) =>
            {
                pages.Canvas.Hairline(ReportPages.Left, top, pages.Room);
                if (status.Count > 0 || isBeforeTitle)
                {
                    pages.Canvas.Icon(record.Tone, isBeforeTitle ? ReportPages.Left : statusLeft, top + Above + 1.5, HouseStyle.IconSize);
                }
            });
            foreach (var row in facts)
            {
                pages.Lay(row, FactEdge, FactEdge);
            }
        });
    }

    /// <summary>
    /// Prepares a QR code with its explanation at its right side.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The part.</returns>
    public ReportPiece Code(ReportCode code)
    {
        ArgumentNullException.ThrowIfNull(code);
        var left = ReportPages.Left + HouseStyle.CodeSize + PanelGap;
        var room = pages.Room - HouseStyle.CodeSize - PanelGap;
        var figure = pages.Element(null, "Figure", $"/Alt <FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(code.Address))}>");
        var node = pages.Element(null, "P");
        List<ReportLine> lines = [.. Lines(code.Text, HouseStyle.BodySize, room, HouseStyle.Ink, node), .. Lines(code.Address, HouseStyle.SmallSize, room, HouseStyle.Muted, node)];
        var text = new ReportCell(left, lines);
        var height = Math.Max(HouseStyle.CodeSize, text.Height);
        return new ReportPiece(height, follower =>
        {
            pages.Keep(height + follower);
            pages.Keep(height);
            DrawCode(code.Address, figure);
            if (text.Height < HouseStyle.CodeSize)
            {
                // The text stands level with the middle of the code.
                pages.Lay([text], (HouseStyle.CodeSize - text.Height) / 2, (HouseStyle.CodeSize - text.Height) / 2);
            }
            else
            {
                pages.Lay([text]);
            }
        });
    }

    /// <summary>
    /// The runs of dark squares of a QR code.
    /// </summary>
    /// <param name="address">What the code holds.</param>
    /// <returns>The number of squares of a side and the runs: the row, the first column and the length.</returns>
    private static (int Count, List<(int Row, int Column, int Length)> Runs) Encode(string address)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(address, QRCodeGenerator.ECCLevel.M);
        var matrix = data.ModuleMatrix;
        var runs = new List<(int, int, int)>();
        for (var row = 0; row < matrix.Count; row++)
        {
            var length = 0;
            for (var column = 0; column <= matrix.Count; column++)
            {
                if (column < matrix.Count && matrix[row][column])
                {
                    length++;
                }
                else if (length > 0)
                {
                    runs.Add((row, column - length, length));
                    length = 0;
                }
            }
        }

        return (matrix.Count, runs);
    }

    /// <summary>
    /// Adds an element inside another one.
    /// </summary>
    /// <param name="parent">What it stands in (none: the file has no structure).</param>
    /// <param name="tag">What it is.</param>
    /// <returns>The element.</returns>
    private ReportNode? Inside(ReportNode? parent, string tag) => parent is null ? null : pages.Element(parent, tag);

    /// <summary>
    /// Breaks a text into lines of one shade.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="size">The size.</param>
    /// <param name="room">The width of the column.</param>
    /// <param name="shade">The shade.</param>
    /// <param name="node">The element it belongs to.</param>
    /// <param name="isBold">Whether it is bold.</param>
    /// <returns>The lines.</returns>
    private List<ReportLine> Lines(string text, double size, double room, ReportShade shade, ReportNode? node, bool isBold = false)
        => pages.Break(text, size, room, isBold).ConvertAll(line => new ReportLine(line, shade, node));

    /// <summary>
    /// The facts of a record: the names at the left, the values beside them.
    /// </summary>
    /// <param name="facts">The facts.</param>
    /// <param name="section">The element of the record.</param>
    /// <returns>The rows.</returns>
    private List<List<ReportCell>> FactRows(IReadOnlyList<ReportFact> facts, ReportNode? section)
    {
        var names = pages.Room * 0.3;
        var list = facts.Count == 0 ? null : Inside(section, "L");
        return [.. facts.Select(Row)];

        List<ReportCell> Row(ReportFact fact)
        {
            var item = Inside(list, "LI");
            return
            [
                new(ReportPages.Left, Lines(fact.Name, HouseStyle.SmallSize, names, HouseStyle.Muted, Inside(item, "Lbl"))),
                new(ReportPages.Left + names + PanelEdge, Lines(fact.Value, HouseStyle.GridSize, pages.Room - names - PanelEdge, HouseStyle.Ink, Inside(item, "LBody"))),
            ];
        }
    }

    /// <summary>
    /// Lays the panel: whole when it fits on a page, else row by row.
    /// </summary>
    /// <param name="rows">The rows of facts.</param>
    /// <param name="height">The height of the whole panel.</param>
    /// <param name="follower">The height that must stay on its page under it.</param>
    private void LayPanel(List<List<ReportCell>> rows, double height, double follower)
    {
        if (height > pages.Column)
        {
            foreach (var row in rows)
            {
                pages.Lay(row, PanelStep, PanelStep, (top, part) => pages.Canvas.Rectangle(ReportPages.Left, top, pages.Room, part, HouseStyle.Panel));
            }

            return;
        }

        pages.Keep(height + follower);
        pages.Keep(height);
        pages.Canvas.Rounded(ReportPages.Left, pages.Place, pages.Room, height, HouseStyle.Radius, HouseStyle.Panel);
        pages.Advance(PanelEdge);
        for (var i = 0; i < rows.Count; i++)
        {
            pages.Lay(rows[i], i == 0 ? 0 : PanelStep);
        }

        pages.Advance(PanelEdge);
    }

    /// <summary>
    /// Draws the framed word at the right side of the title.
    /// </summary>
    /// <param name="mark">The word.</param>
    /// <returns>The width of the frame.</returns>
    private double DrawMark(string mark)
    {
        const double Inner = 11;
        const double Frame = 1.4;
        var lines = pages.Break(mark.ToUpper(CultureInfo.CurrentCulture), HouseStyle.BodySize, pages.Room / 3, isBold: true);
        var width = lines.Max(static l => LineBreaker.Measure(l.Glyphs, l.Size)) + (2 * Inner);
        var height = lines.Sum(static l => l.Height) + 10;
        var left = ReportPages.Left + pages.Room - width;
        pages.Canvas.Rounded(left, pages.Place, width, height, HouseStyle.Radius - 2, HouseStyle.Black, Frame);
        pages.Open(pages.Element(null, "P"));
        var top = pages.Place + 5;
        foreach (var line in lines)
        {
            pages.Canvas.Text(line, left + Inner, top, HouseStyle.Black);
            top += line.Height;
        }

        pages.Close();
        return width;
    }

    /// <summary>
    /// Draws a QR code at the place of the next part.
    /// </summary>
    /// <param name="address">What it holds.</param>
    /// <param name="figure">Its element.</param>
    private void DrawCode(string address, ReportNode? figure)
    {
        var (count, runs) = Encode(address);
        pages.Open(figure);
        pages.Canvas.Squares(runs, count, ReportPages.Left, pages.Place, HouseStyle.CodeSize);
        pages.Close();
    }
}
