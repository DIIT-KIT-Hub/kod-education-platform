using System.Text;
using System.Text.RegularExpressions;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Mends what the recognizer is known to read wrong in Ukrainian documents, before a recognized text is kept or shown for a
/// card (the corpus of real documents, <c>docs/reviews/2027-01-02-text-corpus.md</c>): the number sign, read as «Ne», «Мо» or
/// «Хо» before a number, and a word of both scripts, whose Latin letters are Cyrillic ones that look the same. A word of
/// Latin letters alone is left as it is read: it may be a Latin word, and the search takes the letters for one another
/// (<see cref="SearchFolding"/>).
/// </summary>
internal static partial class RecognizedWords
{
    /// <summary>
    /// The Latin letters that look like Cyrillic ones, each case by itself.
    /// </summary>
    private const string Latin = "ABCEHIKMOPTXYaceikopxy";

    /// <summary>
    /// The Cyrillic letters they look like.
    /// </summary>
    private const string Cyrillic = "АВСЕНІКМОРТХУасеікорху";

    /// <summary>
    /// Mends a recognized text.
    /// </summary>
    /// <param name="text">The text as the recognizer read it.</param>
    /// <returns>The text with the number signs and the words of two scripts mended.</returns>
    public static string Mend(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var numbered = NumberSign().Replace(text, "№ ");
        StringBuilder? mended = null;
        for (var at = 0; at < numbered.Length;)
        {
            if (!char.IsLetter(numbered[at]))
            {
                at++;
                continue;
            }

            var start = at;
            var (cyrillic, twins, others) = (false, false, false);
            for (; at < numbered.Length && char.IsLetter(numbered[at]); at++)
            {
                var letter = numbered[at];
                if (letter is >= '\u0400' and <= '\u04FF')
                {
                    cyrillic = true;
                }
                else if (Latin.Contains(letter, StringComparison.Ordinal))
                {
                    twins = true;
                }
                else
                {
                    others = true;
                }
            }

            if (!cyrillic || !twins || others)
            {
                continue;
            }

            mended ??= new StringBuilder(numbered);
            for (var i = start; i < at; i++)
            {
                if (Latin.IndexOf(numbered[i], StringComparison.Ordinal) is >= 0 and var twin)
                {
                    mended[i] = Cyrillic[twin];
                }
            }
        }

        return mended?.ToString() ?? numbered;
    }

    /// <summary>
    /// What the recognizer writes for the number sign: «Ne», «No», «Мо», «Хо», «Ме», «Хе» right before a number.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"(?<![\p{L}\p{Nd}])(?:N[eoо°º]|[МХ][ое]|[MX][oe])\.?[ ]?(?=\d)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NumberSign();
}
