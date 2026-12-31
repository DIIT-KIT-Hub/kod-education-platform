using System.Globalization;
using System.Xml;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace ODC.Processing.Core.Workbooks;

/// <summary>
/// Reads the first sheet of an uploaded workbook as text without evaluating anything of it (audit WEB-01). ClosedXML
/// calculates a formula that has no stored value as soon as its cell is read, and while it opens a workbook it walks
/// every cell of the range of an array formula or a hyperlink, so a file of a kilobyte could hold a processor of the
/// server all organizations share for hours. The sheet is therefore streamed here: a formula refuses the file, the texts
/// are taken as they are, and only the numbers, dates, flags and errors, with their number formats, go to ClosedXML in a
/// workbook built anew — nothing else of the file reaches it. The size of the sheet, the characters read and the time
/// are bounded (<see cref="TableBudget"/>). What the person does not see in the file is not read behind their back: data in a
/// hidden sheet, row or column refuses it.
/// </summary>
internal static class WorkbookReader
{
    /// <summary>
    /// The longest number format (the limit of Excel).
    /// </summary>
    private const int MaxFormatLength = 255;

    /// <summary>
    /// The most different number formats the cells of a sheet may use (Excel keeps some 250 of a workbook's own).
    /// </summary>
    private const int MaxFormats = 1_000;

    /// <summary>
    /// The last column of a sheet (XFD).
    /// </summary>
    private const int LastColumn = 16_384;

    /// <summary>
    /// The last row of a sheet.
    /// </summary>
    private const int LastRow = 1_048_576;

    /// <summary>
    /// The most elements of a part that is loaded whole (the workbook and its styles).
    /// </summary>
    private const int MaxElementsInMemory = 400_000;

    /// <summary>
    /// How deep the elements of a part may lie in each other: the library reads some of them by calling itself.
    /// </summary>
    private const int MaxDepth = 32;

    /// <summary>
    /// The most elements of one text: a cell formatted letter by letter has some thousands, and the library keeps them all at once.
    /// </summary>
    private const int MaxPartsOfText = 10_000;

    /// <summary>
    /// The namespace of a sheet's elements.
    /// </summary>
    private const string SheetNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>
    /// How values are shown: as in the cabinet, whichever process reads them and whatever language its request has.
    /// </summary>
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("uk-UA");

    /// <summary>
    /// Reads the cells of the first sheet, from its first row and column in use to the last ones.
    /// </summary>
    /// <param name="content">The workbook (seekable).</param>
    /// <param name="maxRows">The most rows (the header included).</param>
    /// <param name="maxColumns">The most columns.</param>
    /// <returns>The rows, each with every column; none for an empty sheet.</returns>
    /// <exception cref="TableRefusedException">The workbook holds a formula, hidden data or too much, or cannot be read.</exception>
    public static TableRows Read(Stream content, int maxRows, int maxColumns)
    {
        switch (WorkbookGuard.Check(content, WorkbookGuard.MaxTableSize))
        {
            case PackageVerdict.Unreadable:
                throw Unreadable();
            case PackageVerdict.TooLarge:
                throw TooLarge();
        }

        var budget = new TableBudget();
        using var document = SpreadsheetDocument.Open(content, isEditable: false, new OpenSettings { AutoSave = false, MaxCharactersInPart = WorkbookGuard.MaxTableSize });
        var workbook = document.WorkbookPart ?? throw Unreadable();
        CheckShape(workbook, budget, MaxElementsInMemory);
        if (FirstSheet(workbook) is not { } sheet)
        {
            return TableRows.None;
        }

        CheckShape(sheet.Part, budget, int.MaxValue);
        var cells = ReadCells(sheet.Part, SharedStrings(workbook, budget), maxRows, maxColumns, budget);
        if (cells.Count == 0)
        {
            return TableRows.None;
        }

        if (sheet.IsHidden)
        {
            throw new TableRefusedException(TableVerdict.HiddenSheet);
        }

        FormatValues(workbook, cells, budget);
        return ToRows(cells);
    }

    /// <summary>
    /// Lays the cells out from the first row and column in use to the last ones.
    /// </summary>
    /// <param name="cells">The cells, one at least.</param>
    /// <returns>The rows, each with every column.</returns>
    private static TableRows ToRows(Dictionary<(int Row, int Column), SheetCell> cells)
    {
        var (top, bottom) = (cells.Keys.Min(static cell => cell.Row), cells.Keys.Max(static cell => cell.Row));
        var (left, right) = (cells.Keys.Min(static cell => cell.Column), cells.Keys.Max(static cell => cell.Column));
        var rows = new List<IReadOnlyList<string>>(bottom - top + 1);
        for (var row = top; row <= bottom; row++)
        {
            var texts = new string[right - left + 1];
            for (var column = left; column <= right; column++)
            {
                texts[column - left] = cells.TryGetValue((row, column), out var cell) ? cell.Text : string.Empty;
            }

            rows.Add(texts);
        }

        return new TableRows(top, rows);
    }

    /// <summary>
    /// Walks a part before the library reads it: how deep its elements lie, how many they are and how long that takes.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <param name="budget">What the reading may take.</param>
    /// <param name="maxElements">The most elements.</param>
    /// <exception cref="TableRefusedException">The part is not built as a program would write it, or holds too much.</exception>
    private static void CheckShape(OpenXmlPart part, TableBudget budget, int maxElements)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = WorkbookGuard.MaxTableSize };
        using var stream = part.GetStream(FileMode.Open, FileAccess.Read);
        using var reader = XmlReader.Create(stream, settings);
        var elements = 0;
        var text = -1;
        var parts = 0;
        while (reader.Read())
        {
            budget.Tick();
            if (reader.Depth > MaxDepth)
            {
                throw Unreadable();
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (++elements > maxElements)
            {
                throw TooLarge();
            }

            // The library reads a whole text with its formatted runs into memory: a file of 262 KB took more than a gigabyte
            // (review R13-F04).
            if (text < 0 || reader.Depth <= text)
            {
                text = reader.LocalName is "si" or "is" ? reader.Depth : -1;
                parts = 0;
            }
            else if (++parts > MaxPartsOfText)
            {
                throw TooLarge();
            }
        }
    }

    /// <summary>
    /// The first worksheet of a workbook (a chart sheet is none).
    /// </summary>
    /// <param name="workbook">The workbook.</param>
    /// <returns>The sheet and whether it is hidden, or null when there is none or it has no content.</returns>
    private static (WorksheetPart Part, bool IsHidden)? FirstSheet(WorkbookPart workbook)
    {
        foreach (var sheet in workbook.Workbook?.Sheets?.Elements<Sheet>() ?? [])
        {
            // Some programs write an empty sheet without a part of its own.
            if (string.IsNullOrEmpty(sheet.Id?.Value))
            {
                return null;
            }

            if (workbook.GetPartById(sheet.Id.Value) is WorksheetPart part)
            {
                return (part, sheet.State?.Value is { } state && state != SheetStateValues.Visible);
            }
        }

        return null;
    }

    /// <summary>
    /// The texts the cells of a workbook share.
    /// </summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="budget">What the reading may take: the table is read whole before any cell names a text of it, so its
    /// size and the time count from here.</param>
    /// <returns>The texts in their order.</returns>
    /// <exception cref="TableRefusedException">The table holds too much.</exception>
    private static List<string> SharedStrings(WorkbookPart workbook, TableBudget budget)
    {
        var strings = new List<string>();
        if (workbook.SharedStringTablePart is not { } table)
        {
            return strings;
        }

        CheckShape(table, budget, int.MaxValue);
        using var reader = OpenXmlReader.Create(table);
        while (reader.Read())
        {
            budget.Tick();
            if (reader.IsStartElement && reader.ElementType == typeof(SharedStringItem) && reader.LoadCurrentElement() is SharedStringItem item)
            {
                var text = TextOf(item);
                budget.TakeShared(text.Length);
                strings.Add(text);
            }
        }

        return strings;
    }

    /// <summary>
    /// The text of a shared or an inline string: its own or that of its formatted runs, without the phonetic hints.
    /// </summary>
    /// <param name="element">The string.</param>
    /// <returns>The text.</returns>
    private static string TextOf(RstType element)
    {
        var runs = element.Elements<Run>().ToList();
        var text = runs.Count > 0 ? string.Concat(runs.Select(static run => run.Text?.Text)) : element.GetFirstChild<DocumentFormat.OpenXml.Spreadsheet.Text>()?.Text;

        // Characters XML cannot hold are written as _x000D_.
        return string.IsNullOrEmpty(text) ? string.Empty : CellText.Clean(XmlConvert.DecodeName(text));
    }

    /// <summary>
    /// Streams the cells of a sheet that hold something.
    /// </summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="strings">The shared texts.</param>
    /// <param name="maxRows">The most rows.</param>
    /// <param name="maxColumns">The most columns.</param>
    /// <param name="budget">What the reading may take.</param>
    /// <returns>The cells by their row and column.</returns>
    /// <exception cref="TableRefusedException">A cell holds a formula or lies too far away.</exception>
    private static Dictionary<(int Row, int Column), SheetCell> ReadCells(WorksheetPart sheet, List<string> strings, int maxRows, int maxColumns, TableBudget budget)
    {
        var cells = new Dictionary<(int Row, int Column), SheetCell>();
        var hiddenColumns = new List<(int First, int Last)>();
        using var reader = OpenXmlReader.Create(sheet);
        var row = 0;
        var column = 0;
        var isRowHidden = false;
        while (reader.Read())
        {
            budget.Tick();
            if (!reader.IsStartElement)
            {
                continue;
            }

            if (reader.ElementType == typeof(Column))
            {
                AddHidden(reader, hiddenColumns);
            }
            else if (reader.ElementType == typeof(Row))
            {
                row = Attribute(reader, "r") is { Length: > 0 } number ? int.Parse(number, NumberStyles.None, CultureInfo.InvariantCulture) : row + 1;
                column = 0;
                isRowHidden = IsHidden(reader, "ht");
            }
            else if (reader.ElementType == typeof(Cell))
            {
                var place = Attribute(reader, "r") is { Length: > 0 } reference ? Place(reference) : (Row: row, Column: column + 1);
                column = place.Column;
                if (ReadCell(reader, place, strings, budget) is not { } cell)
                {
                    continue;
                }

                if (place.Row > maxRows || place.Column > maxColumns)
                {
                    throw new TableRefusedException(TableVerdict.TooWide);
                }

                if (isRowHidden)
                {
                    throw new TableRefusedException(TableVerdict.HiddenCells);
                }

                budget.TakeCell(cell.Text.Length);
                cells[place] = cell;
            }
        }

        // Compared once every cell is read: the settings of the columns stand before the cells only when a program wrote them.
        var used = cells.Keys.Select(static cell => cell.Column).ToHashSet();
        return hiddenColumns.Exists(hidden => used.Any(place => place >= hidden.First && place <= hidden.Last))
            ? throw new TableRefusedException(TableVerdict.HiddenCells)
            : cells;
    }

    /// <summary>
    /// Keeps a group of columns when it is hidden.
    /// </summary>
    /// <param name="reader">The reader, at the start of the group.</param>
    /// <param name="hidden">The hidden groups so far.</param>
    /// <exception cref="TableRefusedException">There are more of them than a sheet has columns.</exception>
    private static void AddHidden(OpenXmlReader reader, List<(int First, int Last)> hidden)
    {
        if (!IsHidden(reader, "width"))
        {
            return;
        }

        if (hidden.Count == LastColumn)
        {
            throw TooLarge();
        }

        hidden.Add((Number("min"), Number("max")));

        int Number(string name) => int.Parse(Attribute(reader, name) ?? string.Empty, NumberStyles.None, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Whether the row or the columns the reader is at are hidden, by the mark or by a size of nothing.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="size">The attribute of the height or the width.</param>
    /// <returns>Whether the person does not see them.</returns>
    private static bool IsHidden(OpenXmlReader reader, string size)
        => Attribute(reader, "hidden") is "1" or "true"
            || (double.TryParse(Attribute(reader, size), NumberStyles.Float, CultureInfo.InvariantCulture, out var length) && length <= 0);

    /// <summary>
    /// Reads one cell, from its start element to its end.
    /// </summary>
    /// <param name="reader">The reader, at the start of the cell.</param>
    /// <param name="place">The row and the column of the cell.</param>
    /// <param name="strings">The shared texts.</param>
    /// <param name="budget">What the reading may take.</param>
    /// <returns>The cell, or null when it is empty.</returns>
    /// <exception cref="TableRefusedException">The cell holds a formula.</exception>
    private static SheetCell? ReadCell(OpenXmlReader reader, (int Row, int Column) place, List<string> strings, TableBudget budget)
    {
        var type = Attribute(reader, "t");
        var style = Attribute(reader, "s");
        string? value = null;
        string? inline = null;
        while (reader.Read() && !(reader.IsEndElement && reader.ElementType == typeof(Cell)))
        {
            budget.Tick();
            if (!reader.IsStartElement)
            {
                continue;
            }

            if (reader.ElementType == typeof(CellFormula))
            {
                var name = XLHelper.GetColumnLetterFromNumber(place.Column) + place.Row.ToString(CultureInfo.InvariantCulture);
                throw new TableRefusedException(TableVerdict.Formula, name);
            }

            if (reader.ElementType == typeof(CellValue))
            {
                value = reader.GetText();
            }
            else if (reader.ElementType == typeof(InlineString) && reader.LoadCurrentElement() is InlineString text)
            {
                inline = TextOf(text);
            }
        }

        var content = type switch
        {
            "s" => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) && index >= 0 && index < strings.Count ? strings[index] : null,
            "inlineStr" => inline,
            _ => value is null ? null : CellText.Clean(value),
        };
        return string.IsNullOrEmpty(content) ? null : new SheetCell(type is "s" or "str" or "inlineStr", type, style, content);
    }

    /// <summary>
    /// Replaces the stored numbers, dates, flags and errors with the text a spreadsheet shows for them. ClosedXML does
    /// it on a workbook built here of nothing but these values and their number formats.
    /// </summary>
    /// <param name="source">The uploaded workbook.</param>
    /// <param name="cells">The cells of the sheet.</param>
    /// <param name="budget">What the reading may take.</param>
    private static void FormatValues(WorkbookPart source, Dictionary<(int Row, int Column), SheetCell> cells, TableBudget budget)
    {
        var values = cells.Where(static cell => !cell.Value.IsText).OrderBy(static cell => cell.Key.Row).ThenBy(static cell => cell.Key.Column).ToList();
        if (values.Count == 0)
        {
            return;
        }

        using var package = new MemoryStream();
        using (var copy = SpreadsheetDocument.Create(package, SpreadsheetDocumentType.Workbook))
        {
            var workbook = copy.AddWorkbookPart();
            var sheet = workbook.AddNewPart<WorksheetPart>();
            workbook.Workbook = new Workbook(
                new WorkbookProperties { Date1904 = source.Workbook?.WorkbookProperties?.Date1904?.Value ?? false },
                new Sheets(new Sheet { Name = "Values", SheetId = 1U, Id = workbook.GetIdOfPart(sheet) }));
            if (source.WorkbookStylesPart is { } styles)
            {
                CheckShape(styles, budget, MaxElementsInMemory);
            }

            var formats = new Formats(source.WorkbookStylesPart?.Stylesheet);
            WriteValues(sheet, values, formats);
            workbook.AddNewPart<WorkbookStylesPart>().Stylesheet = formats.ToStylesheet();
        }

        package.Position = 0;
        using var formatted = new XLWorkbook(package);
        var shown = formatted.Worksheets.First();
        foreach (var (place, cell) in values)
        {
            var text = shown.Cell(place.Row, place.Column).GetFormattedString(Culture);
            budget.TakeText(text.Length);
            cells[place] = cell with { Text = CellText.Clean(text) };
        }
    }

    /// <summary>
    /// Writes a sheet of values.
    /// </summary>
    /// <param name="sheet">The new sheet.</param>
    /// <param name="values">The values in the order of their rows and columns.</param>
    /// <param name="formats">Gives the number format of each.</param>
    private static void WriteValues(WorksheetPart sheet, List<KeyValuePair<(int Row, int Column), SheetCell>> values, Formats formats)
    {
        using var stream = sheet.GetStream(FileMode.Create, FileAccess.Write);
        using var writer = XmlWriter.Create(stream);
        writer.WriteStartElement("worksheet", SheetNamespace);
        writer.WriteStartElement("sheetData", SheetNamespace);
        foreach (var row in values.GroupBy(static value => value.Key.Row))
        {
            var number = row.Key.ToString(CultureInfo.InvariantCulture);
            writer.WriteStartElement("row", SheetNamespace);
            writer.WriteAttributeString("r", number);
            foreach (var (place, cell) in row)
            {
                writer.WriteStartElement("c", SheetNamespace);
                writer.WriteAttributeString("r", XLHelper.GetColumnLetterFromNumber(place.Column) + number);
                writer.WriteAttributeString("s", formats.IndexOf(cell.Style).ToString(CultureInfo.InvariantCulture));
                if (cell.Type is not null)
                {
                    writer.WriteAttributeString("t", cell.Type);
                }

                writer.WriteElementString("v", SheetNamespace, cell.Text);
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    /// <summary>
    /// The row and the column of an address like <c>B12</c>.
    /// </summary>
    /// <param name="reference">The address.</param>
    /// <returns>The row and the column.</returns>
    /// <exception cref="TableRefusedException">It is no address of a cell.</exception>
    private static (int Row, int Column) Place(string reference)
    {
        var column = 0;
        var letters = 0;
        while (letters < reference.Length && letters < 3 && char.IsAsciiLetter(reference[letters]))
        {
            column = (column * 26) + char.ToUpperInvariant(reference[letters]) - 'A' + 1;
            letters++;
        }

        if (column is > 0 and <= LastColumn && int.TryParse(reference.AsSpan(letters), NumberStyles.None, CultureInfo.InvariantCulture, out var row) && row is > 0 and <= LastRow)
        {
            return (row, column);
        }

        throw Unreadable();
    }

    /// <summary>
    /// An attribute of the element the reader is at.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="name">The name (without a namespace).</param>
    /// <returns>The value, or null.</returns>
    private static string? Attribute(OpenXmlReader reader, string name)
    {
        foreach (var attribute in reader.Attributes)
        {
            if (string.Equals(attribute.LocalName, name, StringComparison.Ordinal) && string.IsNullOrEmpty(attribute.NamespaceUri))
            {
                return attribute.Value;
            }
        }

        return null;
    }

    /// <summary>
    /// The refusal of a file that is no readable workbook.
    /// </summary>
    /// <returns>The exception.</returns>
    private static TableRefusedException Unreadable() => new(TableVerdict.Unreadable);

    /// <summary>
    /// The refusal of a workbook that holds too much.
    /// </summary>
    /// <returns>The exception.</returns>
    private static TableRefusedException TooLarge() => new(TableVerdict.TooLarge);

    /// <summary>
    /// A cell that holds something.
    /// </summary>
    /// <param name="IsText">Whether it is a text (else a number, a date, a flag or an error).</param>
    /// <param name="Type">The type as the file gives it.</param>
    /// <param name="Style">The index of its style.</param>
    /// <param name="Text">The text; of a value the stored one until it is formatted.</param>
    private readonly record struct SheetCell(bool IsText, string? Type, string? Style, string Text);

    /// <summary>
    /// The number formats the values of a sheet use: all a style is needed for here.
    /// </summary>
    private sealed class Formats
    {
        /// <summary>
        /// The number format of every style of the uploaded workbook, in their order.
        /// </summary>
        private readonly List<uint> _styles;

        /// <summary>
        /// The formats the uploaded workbook defines itself, by their identifiers.
        /// </summary>
        private readonly Dictionary<uint, string> _codes = [];

        /// <summary>
        /// The formats in use with the style each has in the new workbook (its first style is the general format).
        /// </summary>
        private readonly Dictionary<uint, int> _used = new() { [0U] = 0 };

        /// <summary>
        /// Initializes a new instance of the <see cref="Formats"/> class.
        /// </summary>
        /// <param name="styles">The styles of the uploaded workbook, if it has any.</param>
        public Formats(Stylesheet? styles)
        {
            _styles = [.. styles?.CellFormats?.Elements<CellFormat>().Select(static format => format.NumberFormatId?.Value ?? 0U) ?? []];
            foreach (var format in styles?.NumberingFormats?.Elements<NumberingFormat>() ?? [])
            {
                if (format is { NumberFormatId: { } id, FormatCode.Value: { } code })
                {
                    _codes.TryAdd(id.Value, code);
                }
            }
        }

        /// <summary>
        /// The style of the new workbook that shows a value as its own style does.
        /// </summary>
        /// <param name="style">The index of its style in the uploaded workbook.</param>
        /// <returns>The index in the new one.</returns>
        /// <exception cref="TableRefusedException">There is no such style, or the formats are too long or too many.</exception>
        public int IndexOf(string? style)
        {
            if (_styles.Count == 0 || string.IsNullOrEmpty(style))
            {
                return IndexOf(_styles.FirstOrDefault());
            }

            var index = int.Parse(style, NumberStyles.None, CultureInfo.InvariantCulture);
            return index < _styles.Count ? IndexOf(_styles[index]) : throw Unreadable();
        }

        /// <summary>
        /// The styles of the new workbook.
        /// </summary>
        /// <returns>The stylesheet.</returns>
        public Stylesheet ToStylesheet()
        {
            var sheet = new Stylesheet();
            var own = _used.Keys.Where(_codes.ContainsKey).Select(id => new NumberingFormat { NumberFormatId = id, FormatCode = _codes[id] }).ToList();
            if (own.Count > 0)
            {
                sheet.NumberingFormats = new NumberingFormats(own);
            }

            sheet.CellFormats = new CellFormats(_used.OrderBy(static used => used.Value).Select(static used => new CellFormat { NumberFormatId = used.Key }));
            return sheet;
        }

        /// <summary>
        /// The style of the new workbook with a number format.
        /// </summary>
        /// <param name="format">The identifier of the format.</param>
        /// <returns>The index.</returns>
        private int IndexOf(uint format)
        {
            if (_used.TryGetValue(format, out var known))
            {
                return known;
            }

            if (_used.Count >= MaxFormats || (_codes.TryGetValue(format, out var code) && code.Length > MaxFormatLength))
            {
                throw TooLarge();
            }

            _used[format] = _used.Count;
            return _used[format];
        }
    }
}
