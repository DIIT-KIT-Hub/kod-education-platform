namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// One thing a search asks a text for: a word in any of its forms, a word by its beginning or a phrase. An alternative is
/// the run of words it stands for in a text: a word with an apostrophe is two («п'ять» is «п» and «ять»), a phrase several.
/// </summary>
/// <remarks>
/// Only a phrase asks the index for words that stand one after another. PostgreSQL keeps the place of a word up to the
/// 16 383rd of a text, so past it nothing is found by places; the parts of a word with an apostrophe are asked for together
/// without them, as they always were, and such a word is found wherever it stands.
/// </remarks>
/// <param name="alternatives">What the text may hold, each a run of folded words; as it was typed comes first.</param>
/// <param name="isPrefix">Whether the text only has to hold a word that begins so (then there is one alternative of one word).</param>
/// <param name="isPhrase">Whether the words were typed in quotes, to be found one after another.</param>
internal sealed class SearchTerm(IReadOnlyList<IReadOnlyList<string>> alternatives, bool isPrefix, bool isPhrase = false)
{
    /// <summary>
    /// Gets what the text may hold; as it was typed comes first.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> Alternatives { get; } = alternatives;

    /// <summary>
    /// Gets a value indicating whether the text only has to hold a word that begins so.
    /// </summary>
    public bool IsPrefix { get; } = isPrefix;

    /// <summary>
    /// Gets a value indicating whether the words were typed in quotes, to be found one after another.
    /// </summary>
    public bool IsPhrase { get; } = isPhrase;

    /// <summary>
    /// Gets a value indicating whether other forms of the word are looked for too.
    /// </summary>
    public bool IsExpanded => Alternatives.Count > 1;

    /// <summary>
    /// Gets the part of the query for <c>to_tsquery</c>.
    /// </summary>
    public string Query => IsExpanded ? $"({string.Join(" | ", Alternatives.Select(Write))})" : ExactQuery;

    /// <summary>
    /// Gets the part of the query that takes the word only as it was typed.
    /// </summary>
    public string ExactQuery => IsPrefix ? $"{Write(Alternatives[0])}:*" : Write(Alternatives[0]);

    /// <summary>
    /// Writes an alternative: a word, the words of a phrase one after another, or the parts of a word all together.
    /// </summary>
    /// <param name="words">The words.</param>
    /// <returns>The query.</returns>
    private string Write(IReadOnlyList<string> words) => words.Count == 1 ? words[0] : $"({string.Join(IsPhrase ? " <-> " : " & ", words)})";
}
