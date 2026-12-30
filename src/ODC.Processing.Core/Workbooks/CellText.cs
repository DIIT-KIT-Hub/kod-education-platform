using System.Text;

namespace ODC.Processing.Core.Workbooks;

/// <summary>
/// The text of a cell as it may leave the reader: without U+0000, which no database keeps, and with every half of a broken
/// pair replaced, so that it is always proper Unicode.
/// </summary>
internal static class CellText
{
    /// <summary>
    /// Cleans a text.
    /// </summary>
    /// <param name="text">The text as the file gives it.</param>
    /// <returns>The same text when there is nothing to clean.</returns>
    public static string Clean(string text)
    {
        if (IsClean(text))
        {
            return text;
        }

        var clean = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value != 0)
            {
                clean.Append(rune);
            }
        }

        return clean.ToString();
    }

    /// <summary>
    /// Whether a text may be kept as it is; a proper pair makes no difference, it only is looked at once more.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>Whether it holds neither U+0000 nor a half of a pair.</returns>
    private static bool IsClean(string text)
    {
        foreach (var character in text)
        {
            if (character == '\0' || char.IsSurrogate(character))
            {
                return false;
            }
        }

        return true;
    }
}
