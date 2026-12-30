using System.Text;

namespace ODC.Platform.Shared.Text;

/// <summary>
/// Text as people give it, in one form of Unicode.
/// </summary>
public static class UnicodeText
{
    /// <summary>
    /// The composed form (NFC) of any text: a keyboard of one system types «й» as one character, another one as «и» with a
    /// combining breve. .NET refuses to normalize half a character and a code that is no character at all (U+FFFE): here they
    /// become the replacement character, so a text somebody typed never fails a request (review R10-E08).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The normalized text.</returns>
    public static string ToComposed(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (IsWhole(text))
        {
            return text.Normalize(NormalizationForm.FormC);
        }

        var plain = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            _ = plain.Append(IsCharacter(rune) ? rune : Rune.ReplacementChar);
        }

        return plain.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// The text without the codes that stand for no character (U+FFFE): a page shows nothing in their place, so neither does a
    /// file made of the text. Only for what is drawn, never before a check of the text: a code taken out joins its neighbours.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text to draw; half a character stays as it is.</returns>
    public static string WithoutNoncharacters(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var drawn = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length;)
        {
            var isWhole = Rune.TryGetRuneAt(text, i, out var rune);
            var length = isWhole ? rune.Utf16SequenceLength : 1;
            if (!isWhole || IsCharacter(rune))
            {
                _ = drawn.Append(text, i, length);
            }

            i += length;
        }

        return drawn.Length == text.Length ? text : drawn.ToString();
    }

    /// <summary>
    /// Whether a text holds only whole characters.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsWhole(string text)
    {
        for (var i = 0; i < text.Length;)
        {
            if (!Rune.TryGetRuneAt(text, i, out var rune) || !IsCharacter(rune))
            {
                return false;
            }

            i += rune.Utf16SequenceLength;
        }

        return true;
    }

    /// <summary>
    /// Whether a code stands for a character: Unicode keeps the last two of every plane and U+FDD0 to U+FDEF for none.
    /// </summary>
    /// <param name="rune">The code.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsCharacter(Rune rune) => (rune.Value & 0xFFFE) != 0xFFFE && rune.Value is < 0xFDD0 or > 0xFDEF;
}
