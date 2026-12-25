using System.Globalization;
using System.Text;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// The words looked for in the texts of documents. Whatever a person types is cut into runs of letters and digits, so
/// nothing of it reaches the query language of PostgreSQL as an operator; the query itself is still passed as a parameter.
/// </summary>
internal sealed class SearchTerms
{
    /// <summary>
    /// The most words looked for; those after them are left out.
    /// </summary>
    public const int MaxWords = SearchPattern.MaxWords;

    /// <summary>
    /// The most characters of a word; the rest of a longer one is left out (every word is looked for by its beginning).
    /// </summary>
    public const int MaxWordLength = 64;

    /// <summary>
    /// The letter apostrophe of Ukrainian texts: like the other apostrophes it parts a word for the index and the search
    /// alike, so it does not matter which of them a text uses.
    /// </summary>
    private const char LetterApostrophe = '\u02BC';

    /// <summary>
    /// Initializes a new instance of the <see cref="SearchTerms"/> class.
    /// </summary>
    /// <param name="words">The words.</param>
    private SearchTerms(List<string> words) => Words = words;

    /// <summary>
    /// Gets the words in lower case, each once.
    /// </summary>
    public IReadOnlyList<string> Words { get; }

    /// <summary>
    /// Gets the query for <c>to_tsquery</c>: a text matches when it holds a word that begins with each of them.
    /// </summary>
    public string Query => string.Join(" & ", Words.Select(static w => $"{w}:*"));

    /// <summary>
    /// Reads the words of a search.
    /// </summary>
    /// <param name="search">What the person typed.</param>
    /// <returns>The words, or <see langword="null"/> when there is none to look for.</returns>
    public static SearchTerms? Parse(string? search)
    {
        if (search is null)
        {
            return null;
        }

        // Broken surrogates cannot be normalized: they become replacement characters, which part words.
        var plain = new StringBuilder(search.Length);
        foreach (var rune in search.EnumerateRunes())
        {
            _ = plain.Append(Rune.GetUnicodeCategory(rune) == UnicodeCategory.OtherNotAssigned ? " " : rune.ToString());
        }

        var text = plain.ToString().Normalize(NormalizationForm.FormC);
        var words = new List<string>();
        var start = -1;
        for (var i = 0; i <= text.Length && words.Count < MaxWords; i++)
        {
            if (i < text.Length && IsWordCharacter(text[i]))
            {
                start = start < 0 ? i : start;
                continue;
            }

            if (start >= 0)
            {
                var word = text[start..Math.Min(i, start + MaxWordLength)].ToLowerInvariant();
                if (!words.Contains(word))
                {
                    words.Add(word);
                }

                start = -1;
            }
        }

        return words.Count == 0 ? null : new SearchTerms(words);
    }

    /// <summary>
    /// Whether a character is a part of a word, as the index takes it.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsWordCharacter(char character) => char.IsLetterOrDigit(character) && character != LetterApostrophe;
}
