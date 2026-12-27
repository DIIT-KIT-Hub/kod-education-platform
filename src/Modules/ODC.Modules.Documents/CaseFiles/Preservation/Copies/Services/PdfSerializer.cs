using System.Globalization;
using System.Text;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// Writes the values the strict reader read (<see cref="PdfFile"/>) so that it, and every viewer, reads the same values again.
/// </summary>
internal static class PdfSerializer
{
    /// <summary>
    /// The characters of a name written as they are; every other one is escaped.
    /// </summary>
    private const string PlainInNames = "!\"$&'*+,-.:;=?@\\^_`|~";

    /// <summary>
    /// Writes a value.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>Its text.</returns>
    public static string Write(PdfValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var text = new StringBuilder();
        Append(text, value);
        return text.ToString();
    }

    /// <summary>
    /// Appends a value. The reader refuses what nests deeper than its limit, so the recursion is bounded.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The value.</param>
    private static void Append(StringBuilder text, PdfValue value)
    {
        switch (value.Kind)
        {
            case PdfValueKind.Boolean:
                text.Append(value.Boolean ? "true" : "false");
                break;
            case PdfValueKind.Number:
                AppendNumber(text, value);
                break;
            case PdfValueKind.String:
                text.Append('<').Append(Convert.ToHexString(value.Bytes)).Append('>');
                break;
            case PdfValueKind.Name:
                AppendName(text, value.Name);
                break;
            case PdfValueKind.Reference:
                text.Append(CultureInfo.InvariantCulture, $"{value.ObjectNumber} {value.Generation} R");
                break;
            case PdfValueKind.Array:
                AppendArray(text, value);
                break;
            case PdfValueKind.Dictionary:
                AppendDictionary(text, value);
                break;
            default:
                text.Append("null");
                break;
        }
    }

    /// <summary>
    /// Appends an array.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The array.</param>
    private static void AppendArray(StringBuilder text, PdfValue value)
    {
        text.Append('[');
        var isFirst = true;
        foreach (var item in value.Items)
        {
            if (!isFirst)
            {
                text.Append(' ');
            }

            isFirst = false;
            Append(text, item);
        }

        text.Append(']');
    }

    /// <summary>
    /// Appends a dictionary.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The dictionary.</param>
    private static void AppendDictionary(StringBuilder text, PdfValue value)
    {
        text.Append("<<");
        foreach (var (key, entry) in value.Entries)
        {
            text.Append(' ');
            AppendName(text, key);
            text.Append(' ');
            Append(text, entry);
        }

        text.Append(" >>");
    }

    /// <summary>
    /// Appends a number: a real one keeps its point, so it stays a real one.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The number.</param>
    private static void AppendNumber(StringBuilder text, PdfValue value)
    {
        var number = value.Number.ToString(CultureInfo.InvariantCulture);
        text.Append(number);
        if (!value.IsInteger && !number.Contains('.', StringComparison.Ordinal))
        {
            text.Append(".0");
        }
    }

    /// <summary>
    /// Appends a name.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="name">The name, a character per byte.</param>
    private static void AppendName(StringBuilder text, string name)
    {
        text.Append('/');
        foreach (var character in name)
        {
            if (char.IsAsciiLetterOrDigit(character) || PlainInNames.Contains(character, StringComparison.Ordinal))
            {
                text.Append(character);
            }
            else
            {
                text.Append('#').Append(((int)character).ToString("X2", CultureInfo.InvariantCulture));
            }
        }
    }
}
