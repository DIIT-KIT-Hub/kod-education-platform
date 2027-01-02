namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// The letters the search takes for one another, in the index and in what a person types alike. A recognized scan never
/// holds «ґ» (Tesseract reads it as «г») and often writes a word of capitals in the Latin letters that look the same
/// («OPH» for «ОРН», «PHOKПП» for «РНОКПП»: the corpus of real documents, <c>docs/reviews/2027-01-02-text-corpus.md</c>),
/// and a person types a Latin «i» or «c» in a Ukrainian word without seeing it. So every Latin letter whose capital looks
/// like a Cyrillic one counts as that letter, and «ґ» as «г». Both sides fold the same way, so a Latin word is still found
/// by itself; two different words that fold alike are found together, which costs a search nothing.
/// </summary>
internal static class SearchFolding
{
    /// <summary>
    /// The letters that are folded, in lower case.
    /// </summary>
    public const string From = "abcehikmoptxyґ";

    /// <summary>
    /// What each of them counts as.
    /// </summary>
    public const string To = "авсенікмортхуг";

    /// <summary>
    /// Folds a letter.
    /// </summary>
    /// <param name="character">The letter, in any case.</param>
    /// <returns>The lower-case letter it counts as.</returns>
    public static char Fold(char character)
    {
        var lower = char.ToLowerInvariant(character);
        var at = From.IndexOf(lower, StringComparison.Ordinal);
        return at < 0 ? lower : To[at];
    }

    /// <summary>
    /// Folds a word.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <returns>The word in lower case with its letters folded.</returns>
    public static string Fold(ReadOnlySpan<char> word)
        => string.Create(word.Length, word, static (folded, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                folded[i] = Fold(source[i]);
            }
        });

    /// <summary>
    /// Tells whether a word of a text begins with a searched one.
    /// </summary>
    /// <param name="word">The word of the text.</param>
    /// <param name="searched">The searched word, folded.</param>
    /// <returns>Whether it does.</returns>
    public static bool Begins(ReadOnlySpan<char> word, string searched)
    {
        ArgumentNullException.ThrowIfNull(searched);
        if (word.Length < searched.Length)
        {
            return false;
        }

        for (var i = 0; i < searched.Length; i++)
        {
            if (Fold(word[i]) != searched[i])
            {
                return false;
            }
        }

        return true;
    }
}
