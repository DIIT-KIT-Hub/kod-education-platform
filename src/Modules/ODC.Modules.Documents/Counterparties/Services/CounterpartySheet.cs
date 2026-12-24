using System.Collections.Frozen;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Platform.Infrastructure.Spreadsheets;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Counterparties.Services;

/// <summary>
/// The files of the directory of counterparties: the workbook that is imported with its template, and the export, whose
/// columns are the same.
/// </summary>
internal static class CounterpartySheet
{
    /// <summary>
    /// The most rows of an imported file (the header aside).
    /// </summary>
    public const int MaxRows = 5_000;

    /// <summary>
    /// The most columns of an imported file (the unknown ones are passed over).
    /// </summary>
    private const int MaxColumns = 50;

    /// <summary>
    /// The columns in their order. A file keeps these names whatever the language of the interface, so what one person
    /// prepared another one imports.
    /// </summary>
    private static readonly string[] Headers = ["Вид", "Назва", "Коротка назва", "Код", "Адреса", "Контактна особа", "Посада", "E-mail", "Телефон"];

    /// <summary>
    /// The names a column is known by.
    /// </summary>
    private static readonly FrozenDictionary<string, int> HeaderAliases = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["Вид"] = 0,
        ["Вид контрагента"] = 0,
        ["Тип"] = 0,
        ["Kind"] = 0,
        ["Назва"] = 1,
        ["Повна назва"] = 1,
        ["Name"] = 1,
        ["Коротка назва"] = 2,
        ["Скорочена назва"] = 2,
        ["Short name"] = 2,
        ["Код"] = 3,
        ["ЄДРПОУ"] = 3,
        ["Код ЄДРПОУ"] = 3,
        ["РНОКПП"] = 3,
        ["ІПН"] = 3,
        ["ЄДРПОУ / РНОКПП"] = 3,
        ["Code"] = 3,
        ["Адреса"] = 4,
        ["Address"] = 4,
        ["Контактна особа"] = 5,
        ["Contact"] = 5,
        ["Contact person"] = 5,
        ["Посада"] = 6,
        ["Position"] = 6,
        ["E-mail"] = 7,
        ["Email"] = 7,
        ["Електронна пошта"] = 7,
        ["Телефон"] = 8,
        ["Phone"] = 8,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The words that name a kind in a file.
    /// </summary>
    private static readonly FrozenDictionary<string, CounterpartyKind> KindNames = new Dictionary<string, CounterpartyKind>(StringComparer.OrdinalIgnoreCase)
    {
        ["Юридична особа"] = CounterpartyKind.LegalEntity,
        ["ЮО"] = CounterpartyKind.LegalEntity,
        ["Legal entity"] = CounterpartyKind.LegalEntity,
        ["ФОП"] = CounterpartyKind.Entrepreneur,
        ["Підприємець"] = CounterpartyKind.Entrepreneur,
        ["Фізична особа-підприємець"] = CounterpartyKind.Entrepreneur,
        ["Фізична особа – підприємець"] = CounterpartyKind.Entrepreneur,
        ["Entrepreneur"] = CounterpartyKind.Entrepreneur,
        ["Фізична особа"] = CounterpartyKind.Individual,
        ["ФО"] = CounterpartyKind.Individual,
        ["Individual"] = CounterpartyKind.Individual,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The kind a cell names.
    /// </summary>
    /// <param name="text">The text of the cell.</param>
    /// <returns>The kind, or <see langword="null"/> for another word.</returns>
    public static CounterpartyKind? FindKind(string? text) => text is not null && KindNames.TryGetValue(text, out var kind) ? kind : null;

    /// <summary>
    /// The word a file names a kind by.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The word.</returns>
    public static string NameOf(CounterpartyKind kind) => kind switch
    {
        CounterpartyKind.LegalEntity => "Юридична особа",
        CounterpartyKind.Entrepreneur => "ФОП",
        _ => "Фізична особа",
    };

    /// <summary>
    /// Reads the rows of an uploaded workbook; the empty ones are passed over.
    /// </summary>
    /// <param name="content">The workbook (seekable).</param>
    /// <returns>The rows.</returns>
    /// <exception cref="InvalidDataException">The file cannot be read, is too large or has no such columns; the message is shown to
    /// the person.</exception>
    public static List<CounterpartySheetRow> Read(Stream content)
    {
        List<List<string>> cells;
        try
        {
            cells = WorkbookReader.Read(content, MaxRows + 1, MaxColumns);
        }
        catch (Exception exception) when (exception is not InvalidDataException)
        {
            throw new InvalidDataException(Texts.T("Не вдалося прочитати файл XLSX. Переконайтеся, що це коректна книга Excel."), exception);
        }

        if (cells.Count == 0)
        {
            return [];
        }

        var columns = MapHeaders(cells[0]);
        var rows = new List<CounterpartySheetRow>();
        for (var i = 1; i < cells.Count; i++)
        {
            var row = cells[i];
            if (row.TrueForAll(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            rows.Add(new CounterpartySheetRow(i + 1, Cell(0), Cell(1), Cell(2), Cell(3), Cell(4), Cell(5), Cell(6), Cell(7), Cell(8)));

            string? Cell(int column)
                => columns.TryGetValue(column, out var index) && index < row.Count && !string.IsNullOrWhiteSpace(row[index]) ? row[index].Trim() : null;
        }

        return rows;
    }

    /// <summary>
    /// Writes a file with the columns of the import.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="rows">The rows.</param>
    /// <returns>The content.</returns>
    public static byte[] Write(RegisterFormat format, IEnumerable<CounterpartySheetRow> rows)
        => RegisterSheet.Write(
            format,
            Texts.T("Контрагенти"),
            Headers,
            rows.Select(IReadOnlyList<string?> (r) => [r.Kind, r.Name, r.ShortName, r.Code, r.Address, r.ContactName, r.Position, r.Email, r.Phone]));

    /// <summary>
    /// Finds the known columns in the header.
    /// </summary>
    /// <param name="header">The first row of the file.</param>
    /// <returns>The number of a column → its place in the file.</returns>
    /// <exception cref="InvalidDataException">A required column is missing.</exception>
    private static Dictionary<int, int> MapHeaders(List<string> header)
    {
        var map = new Dictionary<int, int>();
        for (var i = 0; i < header.Count; i++)
        {
            if (HeaderAliases.TryGetValue(header[i].Trim(), out var column))
            {
                map.TryAdd(column, i);
            }
        }

        // The kind and the name: without them no row says anything.
        var missing = Headers.Take(2).Where((_, column) => !map.ContainsKey(column)).ToList();
        return missing.Count == 0
            ? map
            : throw new InvalidDataException(Texts.T("У файлі немає обов'язкових стовпців: {0}. Додайте їх або візьміть шаблон.", string.Join(", ", missing)));
    }
}
