using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// What is looked for in the texts of documents. PostgreSQL only lowers the case of a text, and the forms of Ukrainian words
/// are added to the query (<see cref="IWordForms"/>), so the index knows no dictionary and a new one changes nothing in it:
/// <list type="bullet">
/// <item>a word of the dictionary is found in any of its forms («договору» finds «договір»);</item>
/// <item>any other word — a name, a number, half a word — and one with an asterisk («догов*») by its beginning;</item>
/// <item>a phrase in quotes exactly as it was typed, its words one after another.</item>
/// </list>
/// Whatever a person types is cut into runs of letters and digits, so nothing of it reaches the query language of PostgreSQL
/// as an operator; the query itself is still passed as a parameter.
/// </summary>
internal sealed class SearchTerms
{
    /// <summary>
    /// The most words looked for, those of phrases among them; those after them are left out.
    /// </summary>
    public const int MaxWords = SearchPattern.MaxWords;

    /// <summary>
    /// The most characters of a word; the rest of a longer one is left out (such a one is looked for by its beginning).
    /// </summary>
    public const int MaxWordLength = 64;

    /// <summary>
    /// The most forms of one word that are looked for. The richest word of the dictionary has 78; a word that is a form of
    /// several others may have more.
    /// </summary>
    public const int MaxForms = 128;

    /// <summary>
    /// The most words of the whole query, the forms counted. PostgreSQL looks each of them up in the index, so it bounds the
    /// work of one search; a word whose forms find no room any more is looked for by its beginning.
    /// </summary>
    public const int MaxQueryWords = 600;

    /// <summary>
    /// The letter apostrophe of Ukrainian texts: like the other apostrophes it parts a word for the index and the search
    /// alike, so it does not matter which of them a text uses.
    /// </summary>
    private const char LetterApostrophe = '\u02BC';

    /// <summary>
    /// The stress mark over a letter of a word copied from a dictionary.
    /// </summary>
    private const string StressMark = "\u0301";

    /// <summary>
    /// Initializes a new instance of the <see cref="SearchTerms"/> class.
    /// </summary>
    /// <param name="terms">The terms.</param>
    private SearchTerms(List<SearchTerm> terms) => Terms = terms;

    /// <summary>
    /// Gets the terms, each once: a text matches when it holds all of them.
    /// </summary>
    public IReadOnlyList<SearchTerm> Terms { get; }

    /// <summary>
    /// Gets the query for <c>to_tsquery</c>.
    /// </summary>
    public string Query => string.Join(" & ", Terms.Select(static t => t.Query));

    /// <summary>
    /// Gets the query that takes every word only as it was typed, by which a text with that very form ranks higher; or
    /// <see langword="null"/> when <see cref="Query"/> looks for no other forms.
    /// </summary>
    public string? ExactQuery => Terms.Any(static t => t.IsExpanded) ? string.Join(" & ", Terms.Select(static t => t.ExactQuery)) : null;

    /// <summary>
    /// Reads what to look for.
    /// </summary>
    /// <param name="search">What the person typed.</param>
    /// <param name="forms">The forms of Ukrainian words.</param>
    /// <returns>The terms, or <see langword="null"/> when there is nothing to look for.</returns>
    public static SearchTerms? Parse(string? search, IWordForms forms)
    {
        ArgumentNullException.ThrowIfNull(forms);
        if (search is null)
        {
            return null;
        }

        // What is no character becomes the replacement character, which parts words.
        var text = UnicodeText.ToComposed(search).Replace(StressMark, string.Empty, StringComparison.Ordinal);
        var terms = new SearchTermsReader(text, forms).Read();
        return terms.Count == 0 ? null : new SearchTerms(terms);
    }

    /// <summary>
    /// Whether a character is a part of a word, as the index takes it.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsWordCharacter(char character) => char.IsLetterOrDigit(character) && character != LetterApostrophe;
}
