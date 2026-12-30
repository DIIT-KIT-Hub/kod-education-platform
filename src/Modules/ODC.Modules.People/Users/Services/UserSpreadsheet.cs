using System.Collections.Frozen;
using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Infrastructure.Spreadsheets;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Services;

/// <summary>
/// Makes the rows of people out of an uploaded table, which <see cref="ITableReader"/> reads: here nothing opens a file.
/// </summary>
/// <param name="reader">Reads the uploaded tables.</param>
internal sealed class UserSpreadsheet(ITableReader reader) : IUserSpreadsheet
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
    /// The columns no file can do without, in the order of <see cref="UserTable"/>.
    /// </summary>
    private static readonly string[] Required = ["Email", "Прізвище", "Ім'я"];

    /// <summary>
    /// Maps accepted header spellings (Ukrainian and English) to column indexes in the order of
    /// <see cref="UserTable"/>.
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
    public async Task<Result<IReadOnlyList<UserSheetRow>>> ReadAsync(Stream content, long length, SpreadsheetFormat format, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var table = await reader.ReadAsync(content, length, format == SpreadsheetFormat.Csv ? TableFormat.Csv : TableFormat.Xlsx, MaxRows + 1, MaxColumns, cancellationToken);
        return table.IsSuccess ? Map(table.Value) : table.Error;
    }

    /// <summary>
    /// Makes rows of people out of the rows of a table; the empty ones are passed over.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <returns>The rows, or the refusal of a table without the columns nobody can do without.</returns>
    internal static Result<IReadOnlyList<UserSheetRow>> Map(UploadedTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (table.Rows.Count == 0)
        {
            return Array.Empty<UserSheetRow>();
        }

        var header = table.FindHeader(static row => Missing(MapHeaders(row)).Count == 0);
        var map = MapHeaders(table.Rows[header]);
        if (Missing(map) is { Count: > 0 } missing)
        {
            return Error.Validation(Texts.T("У файлі немає обов'язкових стовпців: {0}. Додайте їх або візьміть шаблон.", string.Join(", ", missing)));
        }

        var rows = new List<UserSheetRow>(table.Rows.Count - 1);
        for (var i = header + 1; i < table.Rows.Count; i++)
        {
            var cells = table.Rows[i];
            string? Cell(int column) => map.TryGetValue(column, out var index) && index < cells.Count && !string.IsNullOrWhiteSpace(cells[index])
                ? cells[index].Trim()
                : null;

            if (cells.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            rows.Add(new UserSheetRow(table.NumberOf(i), Cell(0) ?? string.Empty, Cell(1) ?? string.Empty, Cell(2) ?? string.Empty, Cell(3), Cell(4), Cell(5), Cell(6), Cell(7), Cell(8), Cell(9)));
        }

        return rows;
    }

    /// <summary>
    /// Maps known columns to their index in the header row.
    /// </summary>
    /// <param name="header">The header row.</param>
    /// <returns>Known column number → cell index.</returns>
    private static Dictionary<int, int> MapHeaders(IReadOnlyList<string> header)
    {
        var map = new Dictionary<int, int>();
        for (var i = 0; i < header.Count; i++)
        {
            if (HeaderAliases.TryGetValue(header[i].Trim().Trim('\uFEFF'), out var column))
            {
                map.TryAdd(column, i);
            }
        }

        return map;
    }

    /// <summary>
    /// The required columns a header does not name.
    /// </summary>
    /// <param name="map">The columns it names.</param>
    /// <returns>Their names.</returns>
    private static List<string> Missing(Dictionary<int, int> map) => [.. Required.Where((_, column) => !map.ContainsKey(column))];
}
