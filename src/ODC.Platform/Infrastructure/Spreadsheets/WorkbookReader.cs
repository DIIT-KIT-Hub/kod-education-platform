using System.Diagnostics;
using System.Globalization;
using System.Xml;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Infrastructure.Spreadsheets;

/// <summary>
/// Reads the first sheet of an uploaded workbook as text without evaluating anything of it (audit WEB-01). ClosedXML
/// calculates a formula that has no stored value as soon as its cell is read, and while it opens a workbook it walks
/// every cell of the range of an array formula or a hyperlink, so a file of a kilobyte could hold a processor of the
/// server all organizations share for hours. The sheet is therefore streamed here: a formula refuses the file, the texts
/// are taken as they are, and only the numbers, dates, flags and errors, with their number formats, go to ClosedXML in a
/// workbook built anew — nothing else of the file reaches it. The size of the sheet, the characters read and the time
/// are bounded.
/// </summary>
public static class WorkbookReader
{
    /// <summary>
    /// The most characters the cells of a sheet may hold together (a long text many cells share counts for each).
    /// </summary>
    private const int MaxCharacters = 20_000_000;

    /// <summary>
    /// The most texts the table the cells share may hold: twice the cells the largest sheet anybody imports has, and far
    /// fewer than the empty entries a table of the largest unpacked size could hold.
    /// </summary>
    private const int MaxSharedStrings = 2_000_000;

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
    /// The namespace of a sheet's elements.
    /// </summary>
    private const string SheetNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>
    /// The longest a sheet may be read.
    /// </summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Reads the cells of the first sheet, from its first row and column in use to the last ones.
    /// </summary>
    /// <param name="content">The workbook (seekable).</param>
    /// <param name="maxRows">The most rows (the header included).</param>
    /// <param name="maxColumns">The most columns.</param>
    /// <returns>The rows, each with every column; none for an empty sheet.</returns>
    /// <exception cref="InvalidDataException">The workbook holds a formula or too much, or cannot be read.</exception>
    public static List<List<string>> Read(Stream content, int maxRows, int maxColumns)
    {
        ArgumentNullException.ThrowIfNull(content);
        WorkbookGuard.CheckPackage(content);
        using var document = SpreadsheetDocument.Open(content, isEditable: false, new OpenSettings { AutoSave = false, MaxCharactersInPart = WorkbookGuard.MaxUnpackedSize });
        var workbook = document.WorkbookPart ?? throw Unreadable();
        var budget = new Budget();
        var cells = FirstSheet(workbook) is { } sheet ? ReadCells(sheet, SharedStrings(workbook, budget), maxRows, maxColumns, budget) : [];
        if (cells.Count == 0)
        {
            return [];
        }

        FormatValues(workbook, cells, budget);
        var (top, bottom) = (cells.Keys.Min(static cell => cell.Row), cells.Keys.Max(static cell => cell.Row));
        var (left, right) = (cells.Keys.Min(static cell => cell.Column), cells.Keys.Max(static cell => cell.Column));
        return
        [
            .. Enumerable.Range(top, bottom - top + 1).Select(row => Enumerable.Range(left, right - left + 1)
                .Select(column => cells.TryGetValue((row, column), out var cell) ? cell.Text : string.Empty)
                .ToList()),
        ];
    }

    /// <summary>
    /// The first worksheet of a workbook (a chart sheet is none).
    /// </summary>
    /// <param name="workbook">The workbook.</param>
    /// <returns>The sheet, or null when there is none or it has no content.</returns>
    private static WorksheetPart? FirstSheet(WorkbookPart workbook)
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
                return part;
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
    /// <exception cref="InvalidDataException">The table holds too much.</exception>
    private static List<string> SharedStrings(WorkbookPart workbook, Budget budget)
    {
        var strings = new List<string>();
        if (workbook.SharedStringTablePart is not { } table)
        {
            return strings;
        }

        using var reader = OpenXmlReader.Create(table);
        while (reader.Read())
        {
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
        return string.IsNullOrEmpty(text) ? string.Empty : XmlConvert.DecodeName(text);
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
    /// <exception cref="InvalidDataException">A cell holds a formula or lies too far away.</exception>
    private static Dictionary<(int Row, int Column), SheetCell> ReadCells(WorksheetPart sheet, List<string> strings, int maxRows, int maxColumns, Budget budget)
    {
        var cells = new Dictionary<(int Row, int Column), SheetCell>();
        using var reader = OpenXmlReader.Create(sheet);
        var row = 0;
        var column = 0;
        while (reader.Read())
        {
            if (!reader.IsStartElement)
            {
                continue;
            }

            if (reader.ElementType == typeof(Row))
            {
                row = Attribute(reader, "r") is { Length: > 0 } number ? int.Parse(number, NumberStyles.None, CultureInfo.InvariantCulture) : row + 1;
                column = 0;
            }
            else if (reader.ElementType == typeof(Cell))
            {
                var place = Attribute(reader, "r") is { Length: > 0 } reference ? Place(reference) : (Row: row, Column: column + 1);
                column = place.Column;
                if (ReadCell(reader, place, strings) is not { } cell)
                {
                    continue;
                }

                if (place.Row > maxRows || place.Column > maxColumns)
                {
                    throw new InvalidDataException(Texts.T("Аркуш завеликий: дозволено до {0} рядків і {1} стовпців (перевірте, чи немає даних у далеких клітинках).", maxRows, maxColumns));
                }

                budget.Take(cell.Text.Length);
                cells[place] = cell;
            }
        }

        return cells;
    }

    /// <summary>
    /// Reads one cell, from its start element to its end.
    /// </summary>
    /// <param name="reader">The reader, at the start of the cell.</param>
    /// <param name="place">The row and the column of the cell.</param>
    /// <param name="strings">The shared texts.</param>
    /// <returns>The cell, or null when it is empty.</returns>
    /// <exception cref="InvalidDataException">The cell holds a formula.</exception>
    private static SheetCell? ReadCell(OpenXmlReader reader, (int Row, int Column) place, List<string> strings)
    {
        var type = Attribute(reader, "t");
        var style = Attribute(reader, "s");
        string? value = null;
        string? inline = null;
        while (reader.Read() && !(reader.IsEndElement && reader.ElementType == typeof(Cell)))
        {
            if (!reader.IsStartElement)
            {
                continue;
            }

            if (reader.ElementType == typeof(CellFormula))
            {
                var name = XLHelper.GetColumnLetterFromNumber(place.Column) + place.Row.ToString(CultureInfo.InvariantCulture);
                throw new InvalidDataException(Texts.T("Клітинка {0} містить формулу. Збережіть файл зі значеннями замість формул і спробуйте ще раз.", name));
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
            _ => value,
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
    private static void FormatValues(WorkbookPart source, Dictionary<(int Row, int Column), SheetCell> cells, Budget budget)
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
            var formats = new Formats(source.WorkbookStylesPart?.Stylesheet);
            WriteValues(sheet, values, formats);
            workbook.AddNewPart<WorkbookStylesPart>().Stylesheet = formats.ToStylesheet();
        }

        package.Position = 0;
        using var formatted = new XLWorkbook(package);
        var shown = formatted.Worksheets.First();
        foreach (var (place, cell) in values)
        {
            var text = shown.Cell(place.Row, place.Column).GetFormattedString();
            budget.Take(text.Length);
            cells[place] = cell with { Text = text };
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
    /// <exception cref="InvalidDataException">It is no address of a cell.</exception>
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
    private static InvalidDataException Unreadable() => new(Texts.T("Не вдалося прочитати файл XLSX. Переконайтеся, що це коректна книга Excel."));

    /// <summary>
    /// A cell that holds something.
    /// </summary>
    /// <param name="IsText">Whether it is a text (else a number, a date, a flag or an error).</param>
    /// <param name="Type">The type as the file gives it.</param>
    /// <param name="Style">The index of its style.</param>
    /// <param name="Text">The text; of a value the stored one until it is formatted.</param>
    private readonly record struct SheetCell(bool IsText, string? Type, string? Style, string Text);

    /// <summary>
    /// What the reading of one sheet may take: characters and time.
    /// </summary>
    private sealed class Budget
    {
        /// <summary>
        /// The time since the reading began.
        /// </summary>
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        /// <summary>
        /// The characters read.
        /// </summary>
        private long _characters;

        /// <summary>
        /// The characters of the texts the cells share.
        /// </summary>
        private long _shared;

        /// <summary>
        /// The texts the cells share.
        /// </summary>
        private int _sharedTexts;

        /// <summary>
        /// Counts the characters of a cell.
        /// </summary>
        /// <param name="characters">The characters.</param>
        /// <exception cref="InvalidDataException">The sheet holds too much.</exception>
        public void Take(int characters)
        {
            _characters += characters;
            if (_characters > MaxCharacters || _clock.Elapsed > Deadline)
            {
                throw WorkbookGuard.TooLarge();
            }
        }

        /// <summary>
        /// Counts a text of the table the cells share.
        /// </summary>
        /// <param name="characters">Its characters.</param>
        /// <exception cref="InvalidDataException">The table holds too much, or the reading took too long.</exception>
        public void TakeShared(int characters)
        {
            _shared += characters;
            _sharedTexts++;
            if (_shared > MaxCharacters || _sharedTexts > MaxSharedStrings || _clock.Elapsed > Deadline)
            {
                throw WorkbookGuard.TooLarge();
            }
        }
    }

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
        /// <exception cref="InvalidDataException">There is no such style, or the formats are too long or too many.</exception>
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
                throw WorkbookGuard.TooLarge();
            }

            _used[format] = _used.Count;
            return _used[format];
        }
    }
}
