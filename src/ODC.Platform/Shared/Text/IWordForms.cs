namespace ODC.Platform.Shared.Text;

/// <summary>
/// Knows the forms of Ukrainian words: a search for «договору» looks for «договір», «договором» and the others too.
/// </summary>
public interface IWordForms
{
    /// <summary>
    /// Finds every form of every word the given one is a form of («людей» gives the forms of «людина»).
    /// </summary>
    /// <param name="word">The word in Ukrainian spelling; «ґ» counts, the case, a stress mark and the kind of the apostrophe do not.</param>
    /// <returns>
    /// The forms in lower case as the dictionary writes them, the given one among them, each once and never none; or
    /// <see langword="null"/> when the word is not in the dictionary (a name, a number, a word of another language or half a word).
    /// </returns>
    IReadOnlyList<string>? FindForms(ReadOnlySpan<char> word);
}
