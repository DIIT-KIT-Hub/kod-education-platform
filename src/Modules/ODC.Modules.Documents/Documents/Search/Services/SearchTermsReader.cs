using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Reads what a person typed into the terms of a search (<see cref="SearchTerms"/>), from its beginning to its end, once.
/// </summary>
/// <param name="text">What was typed, in the composed form of Unicode.</param>
/// <param name="forms">The forms of Ukrainian words.</param>
internal sealed class SearchTermsReader(string text, IWordForms forms)
{
    /// <summary>
    /// The terms read so far.
    /// </summary>
    private readonly List<SearchTerm> _terms = [];

    /// <summary>
    /// What was asked for already: a word typed twice counts once.
    /// </summary>
    private readonly HashSet<string> _asked = new(StringComparer.Ordinal);

    /// <summary>
    /// Where the reading stands.
    /// </summary>
    private int _at;

    /// <summary>
    /// How many words the terms were typed with.
    /// </summary>
    private int _words;

    /// <summary>
    /// How many words the forms of the terms add to the query.
    /// </summary>
    private int _formWords;

    /// <summary>
    /// Reads the terms.
    /// </summary>
    /// <returns>The terms.</returns>
    public List<SearchTerm> Read()
    {
        while (_at < text.Length && _words < SearchTerms.MaxWords)
        {
            if (ClosingOf(text[_at]) is { } closing)
            {
                ReadPhrase(closing);
            }
            else if (SearchTerms.IsWordCharacter(text[_at]))
            {
                ReadWord();
            }
            else
            {
                _at++;
            }
        }

        return _terms;
    }

    /// <summary>
    /// The quotes that end a phrase begun by a character.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns>Any of the quotes that end it, or <see langword="null"/> when the character begins none.</returns>
    private static string? ClosingOf(char character) => character switch
    {
        '"' => "\"",
        '«' => "»",
        '“' => "”",
        '„' => "“”",
        _ => null,
    };

    /// <summary>
    /// Whether a character is an apostrophe a Ukrainian word may be typed with.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsApostrophe(char character) => character is '\'' or '\u2019' or '\u02BC' or '`';

    /// <summary>
    /// Cuts a text into words as the index does: runs of letters and digits, folded. Nothing else ever gets into a query.
    /// </summary>
    /// <param name="part">The text.</param>
    /// <param name="most">The most words.</param>
    /// <returns>The words.</returns>
    private static List<string> Cut(ReadOnlySpan<char> part, int most)
    {
        var words = new List<string>();
        var start = -1;
        for (var i = 0; i <= part.Length && words.Count < most; i++)
        {
            if (i < part.Length && SearchTerms.IsWordCharacter(part[i]))
            {
                start = start < 0 ? i : start;
            }
            else if (start >= 0)
            {
                words.Add(SearchFolding.Fold(part[start..Math.Min(i, start + SearchTerms.MaxWordLength)]));
                start = -1;
            }
        }

        return words;
    }

    /// <summary>
    /// Reads a phrase: its words one after another, just as they were typed. One without an end goes on to the end of the text.
    /// </summary>
    /// <param name="closing">The quotes that end it.</param>
    private void ReadPhrase(string closing)
    {
        var rest = text.AsSpan(_at + 1);
        var length = rest.IndexOfAny(closing.AsSpan());
        var phrase = length < 0 ? rest : rest[..length];
        _at += phrase.Length + 2;
        var words = Cut(phrase, SearchTerms.MaxWords - _words);
        if (words.Count > 0)
        {
            Add(new SearchTerm([words], isPrefix: false, isPhrase: true), words.Count);
        }
    }

    /// <summary>
    /// Reads a word: in all of its forms when the dictionary has it, else by its beginning, like one with an asterisk.
    /// </summary>
    private void ReadWord()
    {
        var start = _at;
        while (_at < text.Length && (SearchTerms.IsWordCharacter(text[_at]) || IsInnerApostrophe(_at)))
        {
            _at++;
        }

        var typed = text.AsSpan(start, _at - start);
        var isBeginning = _at < text.Length && text[_at] == '*';
        if (!isBeginning && FindForms(typed) is { } word)
        {
            Add(word, 1);
            return;
        }

        foreach (var part in Cut(typed, SearchTerms.MaxWords - _words))
        {
            Add(new SearchTerm([[part]], isPrefix: true), 1);
        }
    }

    /// <summary>
    /// Whether an apostrophe stands between two letters, and so inside a word.
    /// </summary>
    /// <param name="at">Where the character stands.</param>
    /// <returns>Whether it does.</returns>
    private bool IsInnerApostrophe(int at)
        => IsApostrophe(text[at]) && at > 0 && at + 1 < text.Length && char.IsLetter(text[at - 1]) && char.IsLetter(text[at + 1]);

    /// <summary>
    /// Makes the term of a word with all of its forms.
    /// </summary>
    /// <param name="typed">The word as it was typed.</param>
    /// <returns>The term, or <see langword="null"/> when the dictionary does not have the word or the query has no room for its forms.</returns>
    private SearchTerm? FindForms(ReadOnlySpan<char> typed)
    {
        if (forms.FindForms(SearchFolding.ToCyrillic(typed)) is not { } found)
        {
            return null;
        }

        var exact = Cut(typed, SearchTerms.MaxWords);
        var alternatives = new List<IReadOnlyList<string>> { exact };
        var known = new HashSet<string>(StringComparer.Ordinal) { string.Join(' ', exact) };
        var words = exact.Count;
        foreach (var form in found)
        {
            // Two forms may fold alike, and the typed one is there already.
            var alternative = Cut(form, SearchTerms.MaxWords);
            if (alternatives.Count < SearchTerms.MaxForms && alternative.Count > 0 && known.Add(string.Join(' ', alternative)))
            {
                alternatives.Add(alternative);
                words += alternative.Count;
            }
        }

        // The words typed without forms are never more than the most words, so the whole query keeps to its limit.
        if (_formWords + words > SearchTerms.MaxQueryWords - SearchTerms.MaxWords)
        {
            return null;
        }

        _formWords += words;
        return new SearchTerm(alternatives, isPrefix: false);
    }

    /// <summary>
    /// Adds a term that was not asked for yet.
    /// </summary>
    /// <param name="term">The term.</param>
    /// <param name="words">How many words it was typed with.</param>
    private void Add(SearchTerm term, int words)
    {
        if (_asked.Add(term.Query))
        {
            _terms.Add(term);
            _words += words;
        }
    }
}
