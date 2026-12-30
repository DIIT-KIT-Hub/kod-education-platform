using System.Buffers;
using System.Globalization;
using System.Text;
using ODC.Platform.Infrastructure.Spreadsheets;
using ODC.Platform.Shared.Text;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// Writes a table as CSV: UTF-8 with a byte order mark, «;», every field in quotes, no field a formula. It holds the heading and
/// the rows alone, so a program reads it without knowing anything about the cabinet.
/// </summary>
internal static class ReportCsv
{
    /// <summary>
    /// What stands in a phone after its plus.
    /// </summary>
    private static readonly SearchValues<char> PhoneCharacters = SearchValues.Create("0123456789 -()");

    /// <summary>
    /// Writes the file.
    /// </summary>
    /// <param name="output">Where the file goes; it stays open.</param>
    /// <param name="table">The table.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public static void Write(Stream output, ReportTable table, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(table);
        using var text = new StreamWriter(output, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true);
        text.NewLine = "\r\n";
        for (var i = 0; i < table.Columns.Count; i++)
        {
            Append(text, i, Safe(table.Columns[i].Title));
        }

        text.WriteLine();
        for (var row = 0; row < table.Rows.Count; row++)
        {
            if (row % 500 == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            for (var i = 0; i < table.Columns.Count; i++)
            {
                Append(text, i, FieldOf(ReportCells.At(table.Rows[row], i), table.Columns[i].Kind));
            }

            text.WriteLine();
        }
    }

    /// <summary>
    /// Writes a field in quotes.
    /// </summary>
    /// <param name="text">The file.</param>
    /// <param name="index">The place of the field in its line.</param>
    /// <param name="value">The value.</param>
    private static void Append(StreamWriter text, int index, string value)
    {
        if (index > 0)
        {
            text.Write(';');
        }

        text.Write('"');
        text.Write(value.Replace("\"", "\"\"", StringComparison.Ordinal));
        text.Write('"');
    }

    /// <summary>
    /// The text of a value: days, moments and amounts as a spreadsheet of the reader's language takes them for what they are.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="kind">The kind of its column.</param>
    /// <returns>The text.</returns>
    private static string FieldOf(object? value, ReportColumnKind kind) => value switch
    {
        null => string.Empty,
        DateOnly day => day.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
        DateTimeOffset moment => TimeZoneInfo.ConvertTime(moment, KyivTime.Zone).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture),
        decimal amount when kind == ReportColumnKind.Money => amount.ToString("0.00", CultureInfo.CurrentCulture),

        // A number the cabinet counted is no formula, whatever its sign.
        decimal or double or int or long => Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty,
        string phone when kind == ReportColumnKind.Code && IsPhone(phone) => phone,
        _ => Safe(ReportCells.Text(value)),
    };

    /// <summary>
    /// A text no spreadsheet takes for a formula.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The safe text.</returns>
    private static string Safe(string value) => value.Length == 0 ? value : SpreadsheetText.Neutralize(value);

    /// <summary>
    /// Whether a value is a phone in the international form, which stays as it is: a program that takes it for a formula makes a
    /// number of it and nothing else.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>Whether it is a plus and digits with spaces, hyphens and brackets.</returns>
    private static bool IsPhone(string value)
        => value.Length > 1 && value[0] == '+' && value.AsSpan(1).IndexOfAnyExcept(PhoneCharacters) < 0 && value.AsSpan(1).IndexOfAnyInRange('0', '9') >= 0;
}
