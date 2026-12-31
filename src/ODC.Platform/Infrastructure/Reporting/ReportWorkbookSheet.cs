using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// Writes the sheets of a workbook cell after cell. A text is always an inline text: nothing a person typed ever becomes a
/// formula (audit WEB-05).
/// </summary>
/// <param name="xml">The part of the sheet.</param>
internal sealed partial class ReportWorkbookSheet(XmlWriter xml)
{
    /// <summary>
    /// The namespace of the parts of a workbook.
    /// </summary>
    public const string Namespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>
    /// The characters of a line of an A4 page in the size of the sheet.
    /// </summary>
    private const double PageWidth = 95;

    /// <summary>
    /// The space at the sides of a cell, and as much for the arrow of the filter in a heading, in characters.
    /// </summary>
    private const double Sides = 2;

    /// <summary>
    /// The day Excel counts from.
    /// </summary>
    private static readonly DateOnly Epoch = new(1899, 12, 30);

    /// <summary>
    /// The first day all programs count alike (Excel believes that the 29th of February of 1900 existed).
    /// </summary>
    private static readonly DateOnly FirstDay = new(1900, 3, 1);

    /// <summary>
    /// Gets the expression of what Excel would read as an escaped character: <c>_x000D_</c>.
    /// </summary>
    [GeneratedRegex("_(?=x[0-9A-Fa-f]{4}_)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Escaped { get; }

    /// <summary>
    /// The letters of a column.
    /// </summary>
    /// <param name="number">The number of the column, from one.</param>
    /// <returns>The letters («AA» for the twenty-seventh).</returns>
    public static string ColumnOf(int number)
    {
        var letters = new StringBuilder();
        while (number > 0)
        {
            number--;
            _ = letters.Insert(0, (char)('A' + (number % 26)));
            number /= 26;
        }

        return letters.ToString();
    }

    /// <summary>
    /// Writes the sheet with the table: it begins in the first cell, so that the file can be imported again.
    /// </summary>
    /// <param name="table">The table, or the part of it that is on this sheet.</param>
    /// <param name="isFirst">Whether the workbook opens at this sheet.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public void WriteTable(ReportTable table, bool isFirst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(table);
        var sample = table.Rows.Take(ReportCells.Sampled).ToList();
        var widest = ReportCells.Widest(table.Columns, table.Rows, static line => line.Length, cancellationToken);
        var widths = table.Columns.Select((column, index) => WidthOf(column, sample, index, widest[index])).ToList();
        var last = ColumnOf(table.Columns.Count);
        var range = string.Create(CultureInfo.InvariantCulture, $"A1:{last}{table.Rows.Count + 1}");

        Start("worksheet");
        Start("sheetPr");
        Empty("pageSetUpPr", ("fitToPage", "1"));
        End();
        Empty("dimension", ("ref", range));
        Start("sheetViews");
        Start("sheetView", ("showGridLines", table.IsForImport ? "1" : "0"), ("tabSelected", isFirst ? "1" : "0"), ("workbookViewId", "0"));
        Empty("pane", ("ySplit", "1"), ("topLeftCell", "A2"), ("activePane", "bottomLeft"), ("state", "frozen"));
        Empty("selection", ("pane", "bottomLeft"), ("activeCell", "A2"), ("sqref", "A2"));
        End();
        End();
        Empty("sheetFormatPr", ("defaultRowHeight", "15"));
        Start("cols");
        for (var i = 0; i < widths.Count; i++)
        {
            // In a file to be filled in the columns have their styles below the table too: a phone typed there stays a text.
            var style = table.IsForImport ? StyleOf(table.Columns[i].Kind) : 0;
            Empty("col", ("min", Digits(i + 1)), ("max", Digits(i + 1)), ("width", Digits(widths[i])), ("style", Digits(style)), ("customWidth", "1"));
        }

        End();
        Start("sheetData");
        Start("row", ("r", "1"));
        for (var i = 0; i < table.Columns.Count; i++)
        {
            Text(i + 1, 1, table.Columns[i].Title, ReportCells.IsNumeric(table.Columns[i].Kind) ? ReportWorkbookStyles.NumericHeading : ReportWorkbookStyles.Heading);
        }

        End();
        for (var i = 0; i < table.Rows.Count; i++)
        {
            if (i % 500 == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            WriteRow(i + 2, table.Rows[i], table.Columns);
        }

        End();
        Empty("autoFilter", ("ref", range));
        WritePrint(table.Title, isLandscape: widths.Sum() > PageWidth);
        Start("ignoredErrors");
        Empty("ignoredError", ("sqref", range), ("numberStoredAsText", "1"));
        End();
        End();
    }

    /// <summary>
    /// Writes the sheet about the file: names with their values under the name of the cabinet and the title.
    /// </summary>
    /// <param name="title">The title of the file.</param>
    /// <param name="facts">The names with the values.</param>
    /// <param name="note">A sentence under them.</param>
    public void WriteAbout(string title, IReadOnlyList<ReportFact> facts, string? note)
    {
        ArgumentNullException.ThrowIfNull(facts);
        Start("worksheet");
        Start("sheetPr");
        Empty("pageSetUpPr", ("fitToPage", "1"));
        End();
        Start("sheetViews");
        Empty("sheetView", ("showGridLines", "0"), ("workbookViewId", "0"));
        End();
        Empty("sheetFormatPr", ("defaultRowHeight", "15"));
        Start("cols");
        Empty("col", ("min", "1"), ("max", "1"), ("width", "30"), ("customWidth", "1"));
        Empty("col", ("min", "2"), ("max", "2"), ("width", "70"), ("customWidth", "1"));
        End();
        Start("sheetData");
        var row = 1;
        WriteTexts(row++, (2, HouseStyle.CabinetName, ReportWorkbookStyles.Cabinet));
        WriteTexts(row++, (2, title, ReportWorkbookStyles.Title));
        row++;
        foreach (var fact in facts)
        {
            WriteTexts(row++, (1, fact.Name, ReportWorkbookStyles.FactName), (2, fact.Value, ReportWorkbookStyles.FactValue));
        }

        if (!string.IsNullOrWhiteSpace(note))
        {
            WriteTexts(row + 1, (2, note, ReportWorkbookStyles.FactValue));
        }

        End();
        WritePrint(title, isLandscape: false);
        End();
    }

    /// <summary>
    /// How wide a column is, in characters.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <param name="rows">Some of the rows.</param>
    /// <param name="index">The index of the column.</param>
    /// <param name="widest">The longest value of a column of no texts.</param>
    /// <returns>The width.</returns>
    private static double WidthOf(ReportColumn column, List<IReadOnlyList<object?>> rows, int index, string widest)
    {
        var lengths = rows.Select(row => ReportCells.Text(ReportCells.At(row, index)).Split('\n').Max(static line => line.Length)).Order().ToList();
        var longest = widest.Split('\n').Max(static line => line.Length);
        var word = column.Title.Split(' ').Max(static w => w.Length) + Sides;
        var weight = column.Weight > 0 ? column.Weight : 1;
        double width = column.Kind switch
        {
            ReportColumnKind.Day => 11,
            ReportColumnKind.Moment => 16,
            ReportColumnKind.Number => Math.Clamp(longest, 8, 24),
            ReportColumnKind.Money => Math.Clamp(longest, 12, 28),
            ReportColumnKind.Code => Math.Clamp(longest, 10, 40),
            _ => Math.Clamp((lengths.Count == 0 ? 18 : lengths[(lengths.Count - 1) * 9 / 10]) * weight, 14, 60),
        };
        return Math.Round(Math.Max(width, word) + Sides, 1);
    }

    /// <summary>
    /// The style of the cells of a kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The number of the style.</returns>
    private static int StyleOf(ReportColumnKind kind) => kind switch
    {
        ReportColumnKind.Code => ReportWorkbookStyles.Code,
        ReportColumnKind.Number => ReportWorkbookStyles.Number,
        ReportColumnKind.Money => ReportWorkbookStyles.Money,
        ReportColumnKind.Day => ReportWorkbookStyles.Day,
        ReportColumnKind.Moment => ReportWorkbookStyles.Moment,
        _ => ReportWorkbookStyles.Text,
    };

    /// <summary>
    /// Writes a number as XML does.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>The digits.</returns>
    private static string Digits(double value) => XmlConvert.ToString(value);

    /// <summary>
    /// The address of a cell.
    /// </summary>
    /// <param name="column">The number of the column.</param>
    /// <param name="row">The number of the row.</param>
    /// <returns>The address («B12»).</returns>
    private static string Place(int column, int row) => ColumnOf(column) + row.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Writes the setup of the print: A4, as wide as the sheet, the title above and the number of the page below.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="isLandscape">Whether the pages lie on their longer side.</param>
    private void WritePrint(string title, bool isLandscape)
    {
        const int LongestTitle = 100;
        Empty("pageMargins", ("left", "0.5"), ("right", "0.5"), ("top", "0.75"), ("bottom", "0.7"), ("header", "0.35"), ("footer", "0.35"));
        Empty("pageSetup", ("paperSize", "9"), ("orientation", isLandscape ? "landscape" : "portrait"), ("fitToWidth", "1"), ("fitToHeight", "0"));
        Start("headerFooter");

        // An ampersand begins a command there, and digits after a size would become a part of it.
        var name = ReportCells.Printable(title, LongestTitle).Replace("&", "&&", StringComparison.Ordinal).Replace('\n', ' ');
        xml.WriteElementString("oddHeader", Namespace, $"&L&9 {name}");
        xml.WriteElementString("oddFooter", Namespace, $"&L&8 {HouseStyle.CabinetName}&R&8 {Texts.T("Сторінка {0} з {1}", "&P", "&N")}");
        End();
    }

    /// <summary>
    /// Writes a row of the table.
    /// </summary>
    /// <param name="number">Its number.</param>
    /// <param name="row">The values.</param>
    /// <param name="columns">The columns.</param>
    private void WriteRow(int number, IReadOnlyList<object?> row, IReadOnlyList<ReportColumn> columns)
    {
        Start("row", ("r", Digits(number)));
        for (var i = 0; i < columns.Count; i++)
        {
            WriteCell(i + 1, number, ReportCells.At(row, i), columns[i].Kind);
        }

        End();
    }

    /// <summary>
    /// Writes a cell of the table by the type of its value.
    /// </summary>
    /// <param name="column">The number of the column.</param>
    /// <param name="row">The number of the row.</param>
    /// <param name="value">The value.</param>
    /// <param name="kind">The kind of the column.</param>
    private void WriteCell(int column, int row, object? value, ReportColumnKind kind)
    {
        switch (value)
        {
            case null or "":
                Empty("c", ("r", Place(column, row)), ("s", Digits(StyleOf(kind))));
                break;
            case int or long or short or byte:
                Value(column, row, Convert.ToString(value, CultureInfo.InvariantCulture)!, ReportWorkbookStyles.Number);
                break;
            case decimal amount:
                Value(column, row, XmlConvert.ToString(amount), kind == ReportColumnKind.Money ? ReportWorkbookStyles.Money : ReportWorkbookStyles.Fraction);
                break;
            case double fraction when double.IsFinite(fraction):
                Value(column, row, XmlConvert.ToString(fraction), ReportWorkbookStyles.Fraction);
                break;
            case DateOnly day when day >= FirstDay:
                Value(column, row, Digits(day.DayNumber - Epoch.DayNumber), ReportWorkbookStyles.Day);
                break;
            case DateTimeOffset moment when moment.Year > FirstDay.Year:
                var local = TimeZoneInfo.ConvertTime(moment, KyivTime.Zone).DateTime;
                Value(column, row, Digits(Math.Round((local - Epoch.ToDateTime(TimeOnly.MinValue)).TotalDays, 8)), ReportWorkbookStyles.Moment);
                break;
            default:
                var text = ReportCells.Text(value);
                Text(column, row, text, kind == ReportColumnKind.Code && !text.Contains('\n', StringComparison.Ordinal) ? ReportWorkbookStyles.Code : ReportWorkbookStyles.Text);
                break;
        }
    }

    /// <summary>
    /// Writes a row of texts.
    /// </summary>
    /// <param name="row">Its number.</param>
    /// <param name="cells">The columns, the texts and their styles.</param>
    private void WriteTexts(int row, params ReadOnlySpan<(int Column, string Text, int Style)> cells)
    {
        Start("row", ("r", Digits(row)));
        foreach (var (column, text, style) in cells)
        {
            Text(column, row, text, style);
        }

        End();
    }

    /// <summary>
    /// Writes a cell with a number.
    /// </summary>
    /// <param name="column">The number of the column.</param>
    /// <param name="row">The number of the row.</param>
    /// <param name="value">The digits.</param>
    /// <param name="style">The style.</param>
    private void Value(int column, int row, string value, int style)
    {
        Start("c", ("r", Place(column, row)), ("s", Digits(style)));
        xml.WriteElementString("v", Namespace, value);
        End();
    }

    /// <summary>
    /// Writes a cell with a text.
    /// </summary>
    /// <param name="column">The number of the column.</param>
    /// <param name="row">The number of the row.</param>
    /// <param name="value">The text.</param>
    /// <param name="style">The style.</param>
    private void Text(int column, int row, string value, int style)
    {
        var text = ReportCells.Printable(value);
        Start("c", ("r", Place(column, row)), ("s", Digits(style)), ("t", "inlineStr"));
        Start("is");
        Start("t");
        xml.WriteAttributeString("xml", "space", null, "preserve");
        xml.WriteString(text.Contains("_x", StringComparison.Ordinal) ? Escaped.Replace(text, "_x005F_") : text);
        End();
        End();
        End();
    }

    /// <summary>
    /// Writes an element without content.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <param name="attributes">Its attributes.</param>
    private void Empty(string name, params ReadOnlySpan<(string Name, string Value)> attributes)
    {
        Start(name, attributes);
        End();
    }

    /// <summary>
    /// Begins an element.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <param name="attributes">Its attributes.</param>
    private void Start(string name, params ReadOnlySpan<(string Name, string Value)> attributes)
    {
        xml.WriteStartElement(name, Namespace);
        foreach (var (attribute, value) in attributes)
        {
            xml.WriteAttributeString(attribute, value);
        }
    }

    /// <summary>
    /// Ends an element.
    /// </summary>
    private void End() => xml.WriteEndElement();
}
