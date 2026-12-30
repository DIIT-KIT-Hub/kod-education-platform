using System.Globalization;
using System.Text;
using System.Xml;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// The values of cells as text, and how the kinds of columns differ.
/// </summary>
internal static class ReportCells
{
    /// <summary>
    /// How many rows are looked at to tell the widths of columns.
    /// </summary>
    public const int Sampled = 200;

    /// <summary>
    /// The longest text of a cell of a workbook (the limit of Excel).
    /// </summary>
    public const int MaxLength = 32_767;

    /// <summary>
    /// A value as a page shows it, in the language of the reader.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    public static string Text(object? value) => value switch
    {
        null => string.Empty,
        string text => text,
        DateOnly day => ReportValues.Day(day),
        DateTimeOffset moment => ReportValues.Moment(moment),
        decimal amount => amount.ToString("#,##0.00", CultureInfo.CurrentCulture),
        _ => Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty,
    };

    /// <summary>
    /// The value of a cell; a row shorter than the heading ends with empty cells.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="column">The index of the column.</param>
    /// <returns>The value.</returns>
    public static object? At(IReadOnlyList<object?> row, int column)
    {
        ArgumentNullException.ThrowIfNull(row);
        return column < row.Count ? row[column] : null;
    }

    /// <summary>
    /// Tells whether the values of a kind stand at the right side of their column.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>Whether they are numbers.</returns>
    public static bool IsNumeric(ReportColumnKind kind) => kind is ReportColumnKind.Number or ReportColumnKind.Money;

    /// <summary>
    /// The rows that tell the widths of the columns: spread evenly over the list, so its end counts as much as its beginning.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <returns>Some of them.</returns>
    public static IEnumerable<IReadOnlyList<object?>> Sample(IReadOnlyList<IReadOnlyList<object?>> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var step = Math.Max(1, (rows.Count + Sampled - 1) / Sampled);
        return Enumerable.Range(0, (rows.Count + step - 1) / step).Select(i => rows[i * step]);
    }

    /// <summary>
    /// A text without the characters XML cannot hold (control characters, halves of surrogate pairs), cut to the longest text
    /// of a cell.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <param name="longest">The most characters.</param>
    /// <returns>What may be written of it.</returns>
    public static string Printable(string value, int longest = MaxLength)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length <= longest && IsPrintable(value))
        {
            return value;
        }

        var text = new StringBuilder(Math.Min(value.Length, longest));
        foreach (var rune in value.ReplaceLineEndings("\n").EnumerateRunes())
        {
            if (text.Length + rune.Utf16SequenceLength > longest)
            {
                break;
            }

            if (!rune.IsBmp || XmlConvert.IsXmlChar((char)rune.Value))
            {
                _ = text.Append(rune);
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Whether a text may be written as it is; one with a pair of surrogates or a carriage return is only looked at once more.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>Whether nothing of it changes.</returns>
    private static bool IsPrintable(string value)
    {
        foreach (var character in value)
        {
            if (character == '\r' || !XmlConvert.IsXmlChar(character))
            {
                return false;
            }
        }

        return true;
    }
}
