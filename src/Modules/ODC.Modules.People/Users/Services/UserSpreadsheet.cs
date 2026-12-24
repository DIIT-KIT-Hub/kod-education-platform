using System.Collections.Frozen;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using CsvHelper;
using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Infrastructure.Spreadsheets;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.People.Users.Services;

/// <summary>
/// Reads and writes user spreadsheets in XLSX (<see cref="WorkbookReader"/>, ClosedXML) and CSV (CsvHelper) formats.
/// </summary>
internal sealed partial class UserSpreadsheet : IUserSpreadsheet
{
    /// <summary>
    /// The maximum number of data rows accepted in one import.
    /// </summary>
    private const int MaxRows = 10_000;

    /// <summary>
    /// The most columns of an imported sheet.
    /// </summary>
    private const int MaxColumns = 100;

    /// <summary>
    /// The column headers written to files, in order.
    /// </summary>
    private static readonly string[] Headers =
        ["Email", "Прізвище", "Ім'я", "По батькові", "Телефон", "Код підрозділу", "Код ролі", "Посада", "Статус", "РНОКПП"];

    /// <summary>
    /// Maps accepted header spellings (Ukrainian and English) to column indexes of <see cref="Headers"/>.
    /// </summary>
    private static readonly FrozenDictionary<string, int> HeaderAliases = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["email"] = 0, ["e-mail"] = 0, ["пошта"] = 0, ["електронна пошта"] = 0,
        ["прізвище"] = 1, ["last name"] = 1, ["last_name"] = 1, ["lastname"] = 1,
        ["ім'я"] = 2, ["імʼя"] = 2, ["ім’я"] = 2, ["first name"] = 2, ["first_name"] = 2, ["firstname"] = 2,
        ["по батькові"] = 3, ["middle name"] = 3, ["middle_name"] = 3, ["middlename"] = 3,
        ["телефон"] = 4, ["phone"] = 4,
        ["код підрозділу"] = 5, ["підрозділ"] = 5, ["unit"] = 5, ["unit_code"] = 5, ["unit code"] = 5,
        ["код ролі"] = 6, ["роль"] = 6, ["role"] = 6, ["role_code"] = 6, ["role code"] = 6,
        ["посада"] = 7, ["position"] = 7, ["title"] = 7,
        ["статус"] = 8, ["status"] = 8,
        ["рнокпп"] = 9, ["іпн"] = 9, ["ідентифікаційний код"] = 9, ["податковий номер"] = 9, ["tax number"] = 9, ["tax_number"] = 9, ["taxnumber"] = 9,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public IReadOnlyList<UserSheetRow> Read(Stream content, SpreadsheetFormat format)
    {
        ArgumentNullException.ThrowIfNull(content);
        var table = format == SpreadsheetFormat.Csv ? ReadCsv(content) : ReadXlsx(Seekable(content));
        if (table.Count == 0)
        {
            return [];
        }

        var map = MapHeaders(table[0]);
        var rows = new List<UserSheetRow>(table.Count - 1);
        for (var i = 1; i < table.Count; i++)
        {
            var cells = table[i];
            string? Cell(int column) => map.TryGetValue(column, out var index) && index < cells.Count && !string.IsNullOrWhiteSpace(cells[index])
                ? cells[index].Trim()
                : null;

            if (cells.TrueForAll(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            rows.Add(new UserSheetRow(i + 1, Cell(0) ?? string.Empty, Cell(1) ?? string.Empty, Cell(2) ?? string.Empty, Cell(3), Cell(4), Cell(5), Cell(6), Cell(7), Cell(8), Cell(9)));
            if (rows.Count > MaxRows)
            {
                throw new InvalidDataException(Texts.T("Файл містить більше {0} рядків.", MaxRows));
            }
        }

        return rows;
    }

    /// <inheritdoc />
    public byte[] Write(IEnumerable<UserSheetRow> rows, SpreadsheetFormat format)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var data = rows.Select(static r => new[] { r.Email, r.LastName, r.FirstName, r.MiddleName, r.PhoneNumber, r.UnitCode, r.RoleCode, r.PositionTitle, r.Status, r.TaxNumber });
        return format == SpreadsheetFormat.Csv ? WriteCsv(Headers, data) : WriteXlsx("Користувачі", Headers, data);
    }

    /// <summary>
    /// Prevents formula injection: an apostrophe goes before every sign that a spreadsheet would take for the beginning of
    /// a formula, at the start of the value and after anything inside it that some program separates fields by (audit
    /// WEB-05): with a comma as the list separator of Windows "Іван,=1+1" is two cells whatever quotes stand around it. A
    /// phone number (a plus, then digits, spaces, hyphens and brackets only) stays as it is, but "+380+HYPERLINK(…)" does
    /// not.
    /// </summary>
    /// <param name="value">The cell value.</param>
    /// <returns>The safe value.</returns>
    internal static string? Neutralize(string? value)
    {
        if (string.IsNullOrEmpty(value) || IsPhone(value))
        {
            return value;
        }

        var safe = FormulaStartPattern().Replace(value, "$0'");
        return safe[0] is '\t' or '\r' or '\n' ? "'" + safe : safe;
    }

    /// <summary>
    /// Maps known columns to their index in the header row.
    /// </summary>
    /// <param name="header">The header row.</param>
    /// <returns>Known column number → cell index.</returns>
    private static Dictionary<int, int> MapHeaders(List<string> header)
    {
        var map = new Dictionary<int, int>();
        for (var i = 0; i < header.Count; i++)
        {
            if (HeaderAliases.TryGetValue(header[i].Trim().Trim('﻿'), out var column))
            {
                map.TryAdd(column, i);
            }
        }

        string[] required = ["Email", "Прізвище", "Ім'я"];
        var missing = required.Where((_, column) => !map.ContainsKey(column)).ToList();
        return missing.Count == 0
            ? map
            : throw new InvalidDataException(Texts.T("У файлі немає обов'язкових стовпців: {0}. Додайте їх або візьміть шаблон.", string.Join(", ", missing)));
    }

    /// <summary>
    /// Reads all cells of the first worksheet as text.
    /// </summary>
    /// <param name="content">The workbook stream.</param>
    /// <returns>The rows.</returns>
    private static List<List<string>> ReadXlsx(Stream content)
    {
        try
        {
            return WorkbookReader.Read(content, MaxRows + 1, MaxColumns);
        }
        catch (Exception exception) when (exception is not InvalidDataException)
        {
            throw new InvalidDataException(Texts.T("Не вдалося прочитати файл XLSX. Переконайтеся, що це коректна книга Excel."), exception);
        }
    }

    /// <summary>
    /// Reads all records of a CSV file. The separator (comma, semicolon, tab or vertical bar) is detected from the start
    /// of the file, UTF-8 is read with or without a byte order mark (UTF-16 is detected from its mark), and badly quoted
    /// fields are recovered instead of failing the import.
    /// </summary>
    /// <param name="content">The CSV stream.</param>
    /// <returns>The rows.</returns>
    private static List<List<string>> ReadCsv(Stream content)
    {
        using var csv = CsvReader.Create(content, CsvReaderOptions.Default with { HasHeader = false }, leaveOpen: true);
        var rows = new List<List<string>>();
        while (csv.Read())
        {
            var row = new List<string>(csv.FieldCount);
            for (var i = 0; i < csv.FieldCount; i++)
            {
                row.Add(csv.GetString(i));
            }

            rows.Add(row);
            if (rows.Count > MaxRows + 1)
            {
                throw new InvalidDataException(Texts.T("Файл містить більше {0} рядків.", MaxRows));
            }
        }

        return rows;
    }

    /// <summary>
    /// Writes a CSV file with a UTF-8 BOM and «;» delimiter (opens correctly in Excel with Ukrainian regional settings),
    /// every field in quotes.
    /// </summary>
    /// <param name="headers">The header row.</param>
    /// <param name="rows">The data rows.</param>
    /// <returns>The file content.</returns>
    private static byte[] WriteCsv(string[] headers, IEnumerable<string?[]> rows)
    {
        using var stream = new MemoryStream();
        var options = CsvWriterOptions.Default with { Separator = ';', Quoting = CsvQuoting.Always, WriteByteOrderMark = true };
        using (var csv = CsvWriter.Create(stream, options, leaveOpen: true))
        {
            foreach (var header in headers)
            {
                csv.WriteField(header);
            }

            csv.EndRecord();
            foreach (var row in rows)
            {
                foreach (var cell in row)
                {
                    csv.WriteField(Neutralize(cell) ?? string.Empty);
                }

                csv.EndRecord();
            }
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Writes a formatted XLSX workbook with a frozen, filterable header row.
    /// </summary>
    /// <param name="sheetName">The worksheet name.</param>
    /// <param name="headers">The header row.</param>
    /// <param name="rows">The data rows.</param>
    /// <returns>The file content.</returns>
    private static byte[] WriteXlsx(string sheetName, string[] headers, IEnumerable<string?[]> rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(sheetName);
        for (var c = 0; c < headers.Length; c++)
        {
            sheet.Cell(1, c + 1).Value = headers[c];
        }

        var r = 2;
        foreach (var row in rows)
        {
            for (var c = 0; c < row.Length; c++)
            {
                // Cells are written as text to keep phone numbers and codes intact.
                sheet.Cell(r, c + 1).SetValue(row[c] ?? string.Empty);
            }

            r++;
        }

        var headerRow = sheet.Row(1);
        headerRow.Style.Font.Bold = true;
        headerRow.Style.Fill.BackgroundColor = XLColor.Black;
        headerRow.Style.Font.FontColor = XLColor.White;
        sheet.SheetView.FreezeRows(1);
        sheet.RangeUsed()?.SetAutoFilter();
        sheet.Columns().AdjustToContents(1, Math.Min(r, 200));

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// Whether a value is a phone number with a country code.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The result.</returns>
    private static bool IsPhone(string value)
        => value.Length > 1 && value[0] == '+' && value.Skip(1).All(static c => char.IsAsciiDigit(c) || c is ' ' or '-' or '(' or ')') && value.Skip(1).Any(char.IsAsciiDigit);

    /// <summary>
    /// A seekable copy of an upload when it cannot seek itself (the package is read twice: checked, then opened).
    /// </summary>
    /// <param name="content">The upload.</param>
    /// <returns>A seekable stream.</returns>
    private static Stream Seekable(Stream content)
    {
        if (content.CanSeek)
        {
            return content;
        }

        var copy = new MemoryStream();
        content.CopyTo(copy);
        copy.Position = 0;
        return copy;
    }

    /// <summary>
    /// Matches the place right before a sign that begins a formula (= + - @ and their full-width forms) at the start of a
    /// value or after a separator (comma, semicolon, vertical bar, tab, line break), white space and quotes in between.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex("(^|[,;|\\t\\r\\n])[\\s\"]*(?=[=+\\-@\\uFF1D\\uFF0B\\uFF0D\\uFF20])", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FormulaStartPattern();
}
