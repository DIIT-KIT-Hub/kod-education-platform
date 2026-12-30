using System.Collections.Frozen;
using System.Globalization;
using ODC.Processing.Core.Workbooks;

namespace ODC.Processing.Core.Protocol;

/// <summary>
/// How a request names a table and a refusal its reason: both sides write and read them here, so they cannot differ.
/// </summary>
public static class TableRequest
{
    /// <summary>
    /// The refusals by their names.
    /// </summary>
    private static readonly FrozenDictionary<string, TableVerdict> Refusals = new Dictionary<string, TableVerdict>(StringComparer.Ordinal)
    {
        [ProcessingOutcomes.NotATable] = TableVerdict.Unreadable,
        [ProcessingOutcomes.TableTooLarge] = TableVerdict.TooLarge,
        [ProcessingOutcomes.TableTooWide] = TableVerdict.TooWide,
        [ProcessingOutcomes.TooManyRows] = TableVerdict.TooManyRows,
        [ProcessingOutcomes.Formula] = TableVerdict.Formula,
        [ProcessingOutcomes.HiddenSheet] = TableVerdict.HiddenSheet,
        [ProcessingOutcomes.HiddenCells] = TableVerdict.HiddenCells,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// The name of a kind (<see cref="ProcessingHeaders.TableKind"/>).
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The name.</returns>
    public static string NameOf(TableKind kind) => kind == TableKind.Csv ? "csv" : "xlsx";

    /// <summary>
    /// The name of a refusal (<see cref="ProcessingHeaders.Outcome"/>).
    /// </summary>
    /// <param name="verdict">The refusal.</param>
    /// <returns>The name.</returns>
    public static string NameOf(TableVerdict verdict) => Refusals.First(refusal => refusal.Value == verdict).Key;

    /// <summary>
    /// The kind of a name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The kind, or <see langword="null"/> for another word.</returns>
    public static TableKind? KindOf(string? name) => name switch
    {
        "xlsx" => TableKind.Xlsx,
        "csv" => TableKind.Csv,
        _ => null,
    };

    /// <summary>
    /// The refusal of a name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The refusal, or <see langword="null"/> for another word.</returns>
    public static TableVerdict? RefusalOf(string? name) => name is not null && Refusals.TryGetValue(name, out var verdict) ? verdict : null;

    /// <summary>
    /// Writes the largest size the cabinet takes (<see cref="ProcessingHeaders.TableSize"/>).
    /// </summary>
    /// <param name="maxRows">The most rows.</param>
    /// <param name="maxColumns">The most columns.</param>
    /// <returns>The value.</returns>
    public static string Format(int maxRows, int maxColumns) => string.Create(CultureInfo.InvariantCulture, $"{maxRows},{maxColumns}");

    /// <summary>
    /// Reads the largest size the cabinet takes.
    /// </summary>
    /// <param name="text">The value.</param>
    /// <param name="maxRows">The most rows.</param>
    /// <param name="maxColumns">The most columns.</param>
    /// <returns>Whether it is two whole numbers from 1 to those of <see cref="TableReader"/>.</returns>
    public static bool TryParse(string? text, out int maxRows, out int maxColumns)
    {
        maxRows = 0;
        maxColumns = 0;
        return text?.Split(',') is [var rows, var columns]
            && int.TryParse(rows, NumberStyles.None, CultureInfo.InvariantCulture, out maxRows)
            && int.TryParse(columns, NumberStyles.None, CultureInfo.InvariantCulture, out maxColumns)
            && maxRows is >= 1 and <= TableReader.MaxRows
            && maxColumns is >= 1 and <= TableReader.MaxColumns;
    }
}
