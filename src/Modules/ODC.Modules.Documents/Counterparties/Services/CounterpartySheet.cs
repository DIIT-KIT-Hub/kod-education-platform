using System.Collections.Frozen;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Platform.Infrastructure.Spreadsheets;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Services;

/// <summary>
/// Makes the rows of counterparties out of an uploaded table, which <see cref="ITableReader"/> reads
/// (<see cref="CounterpartyTable"/> has the same columns).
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
    public const int MaxColumns = 50;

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
    /// Makes rows of counterparties out of the rows of a table; the empty ones are passed over.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <returns>The rows, or the refusal of a table without the columns nobody can do without.</returns>
    public static Result<List<CounterpartySheetRow>> Map(UploadedTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (table.Rows.Count == 0)
        {
            return new List<CounterpartySheetRow>();
        }

        var header = table.FindHeader(static row => Missing(MapHeaders(row)).Count == 0);
        var columns = MapHeaders(table.Rows[header]);
        if (Missing(columns) is { Count: > 0 } missing)
        {
            return Error.Validation(Texts.T("У файлі немає обов'язкових стовпців: {0}. Додайте їх або візьміть шаблон.", string.Join(", ", missing)));
        }

        var rows = new List<CounterpartySheetRow>();
        for (var i = header + 1; i < table.Rows.Count; i++)
        {
            var row = table.Rows[i];
            if (row.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            rows.Add(new CounterpartySheetRow(table.NumberOf(i), Cell(0), Cell(1), Cell(2), Cell(3), Cell(4), Cell(5), Cell(6), Cell(7), Cell(8)));

            string? Cell(int column)
                => columns.TryGetValue(column, out var index) && index < row.Count && !string.IsNullOrWhiteSpace(row[index]) ? row[index].Trim() : null;
        }

        return rows;
    }

    /// <summary>
    /// Finds the known columns in the header.
    /// </summary>
    /// <param name="header">The row with the names of the columns.</param>
    /// <returns>The number of a column → its place in the file.</returns>
    private static Dictionary<int, int> MapHeaders(IReadOnlyList<string> header)
    {
        var map = new Dictionary<int, int>();
        for (var i = 0; i < header.Count; i++)
        {
            if (HeaderAliases.TryGetValue(header[i].Trim(), out var column))
            {
                map.TryAdd(column, i);
            }
        }

        return map;
    }

    /// <summary>
    /// The required columns a header does not name: the kind and the name, without which no row says anything.
    /// </summary>
    /// <param name="map">The columns it names.</param>
    /// <returns>Their names.</returns>
    private static List<string> Missing(Dictionary<int, int> map) => [.. Headers.Take(2).Where((_, column) => !map.ContainsKey(column))];
}
