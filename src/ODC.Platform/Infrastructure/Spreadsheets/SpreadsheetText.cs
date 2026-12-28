using System.Text;

namespace ODC.Platform.Infrastructure.Spreadsheets;

/// <summary>
/// What every exported sheet does to a text before it becomes a cell, so a spreadsheet takes it for text and never for
/// a formula (audit WEB-05). One pass over the value, whatever it holds: a regular expression did the same with a pause
/// that grew with the square of a run of separators (security test of 2026-12-28, S3-02).
/// </summary>
public static class SpreadsheetText
{
    /// <summary>
    /// Prevents formula injection: an apostrophe goes before every sign a spreadsheet would take for the beginning of a
    /// formula (= + - @ and their full-width forms) at the start of the value and after anything inside it that some
    /// program separates fields by (a comma, a semicolon, a vertical bar, a tab, a line break), white space and quotes
    /// in between: with a comma as the list separator of Windows "Іван,=1+1" is two cells whatever quotes stand around
    /// it. A value that begins with a tab or a line break gets an apostrophe in front as well.
    /// </summary>
    /// <param name="value">The value of the cell; not empty.</param>
    /// <returns>The safe value.</returns>
    public static string Neutralize(string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        StringBuilder? safe = null;

        // Whether only white space and quotes stand between this place and the start of the value or a separator.
        var opensField = true;
        for (var i = 0; i < value.Length; i++)
        {
            var symbol = value[i];
            if (IsFormulaSign(symbol))
            {
                if (opensField)
                {
                    safe ??= new StringBuilder(value.Length + 8).Append(value, 0, i);
                    safe.Append('\'');
                }

                opensField = false;
            }
            else if (symbol is ',' or ';' or '|' or '\t' or '\r' or '\n')
            {
                opensField = true;
            }
            else if (symbol != '"' && !char.IsWhiteSpace(symbol))
            {
                opensField = false;
            }

            safe?.Append(symbol);
        }

        var text = safe?.ToString() ?? value;
        return text[0] is '\t' or '\r' or '\n' ? "'" + text : text;
    }

    /// <summary>
    /// Tells whether a character begins a formula in some spreadsheet.
    /// </summary>
    /// <param name="symbol">The character.</param>
    /// <returns><see langword="true"/> for = + - @ and their full-width forms.</returns>
    private static bool IsFormulaSign(char symbol) => symbol is '=' or '+' or '-' or '@' or '\uFF1D' or '\uFF0B' or '\uFF0D' or '\uFF20';
}
