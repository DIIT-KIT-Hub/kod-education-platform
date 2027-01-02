using ODC.Platform.Shared.Text;

namespace ODC.Platform.Infrastructure.Morphology;

/// <summary>
/// The forms of Ukrainian words by the embedded Hunspell dictionary. One copy serves the whole process (a singleton) and is
/// read when a word is first asked about, which a process that answers requests does as it starts (<see cref="WordFormsWarmup"/>);
/// a process that searches nothing pays nothing. It never changes afterwards, so any number of requests read it at once.
/// </summary>
internal sealed class WordForms : IWordForms
{
    /// <summary>
    /// The version of the embedded dictionary (the README beside this file tells how it is replaced).
    /// </summary>
    public const string DictionaryVersion = "6.8.6";

    /// <summary>
    /// The embedded archive of the dictionary, exactly as its authors publish it.
    /// </summary>
    public const string ArchiveName = "hunspell-uk_UA.zip";

    /// <summary>
    /// The embedded groups of words the rules of the dictionary do not link.
    /// </summary>
    private const string SupplementName = "word-forms-supplement.txt";

    /// <summary>
    /// The longest word asked about: nothing longer is a word.
    /// </summary>
    private const int MaxLength = 40;

    /// <summary>
    /// How many times a word with «г» is tried with «ґ» in its place.
    /// </summary>
    private const int MaxTries = 4;

    /// <summary>
    /// The stress mark over a letter.
    /// </summary>
    private const char StressMark = '\u0301';

    /// <summary>
    /// Reads the dictionary when it is first needed, once however many requests ask for it together.
    /// </summary>
    private readonly Lazy<HunspellDictionary> _dictionary = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// Gets the dictionary.
    /// </summary>
    internal HunspellDictionary Dictionary => _dictionary.Value;

    /// <inheritdoc />
    public IReadOnlyList<string>? FindForms(ReadOnlySpan<char> word)
    {
        Span<char> buffer = stackalloc char[MaxLength];
        var length = 0;
        foreach (var character in word)
        {
            if (character == StressMark)
            {
                continue;
            }

            var letter = character is '\u02BC' or '\u2019' or '`' ? '\'' : char.ToLowerInvariant(character);
            if (length == MaxLength || !HunspellDictionary.IsLetter(letter))
            {
                return null;
            }

            buffer[length] = letter;
            length++;
        }

        if (length == 0)
        {
            return null;
        }

        var asked = buffer[..length];
        return Dictionary.FindForms(asked) ?? FindWithTheOtherLetter(asked);
    }

    /// <summary>
    /// Reads the embedded dictionary.
    /// </summary>
    /// <returns>The dictionary.</returns>
    private static HunspellDictionary Load()
    {
        using var archive = Open(ArchiveName);
        using var supplement = Open(SupplementName);
        return HunspellDictionary.Load(archive, supplement);
    }

    /// <summary>
    /// Opens an embedded file.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <returns>Its content.</returns>
    private static Stream Open(string name)
        => typeof(WordForms).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"{typeof(WordForms).Assembly.GetName().Name} has no resource {name}.");

    /// <summary>
    /// Looks for a word written with «г» where the dictionary has «ґ» («ганок» for «ґанок»).
    /// </summary>
    /// <param name="word">The word; it is left as it was.</param>
    /// <returns>The forms, or <see langword="null"/>.</returns>
    private List<string>? FindWithTheOtherLetter(Span<char> word)
    {
        var tries = 0;
        for (var i = 0; i < word.Length && tries < MaxTries; i++)
        {
            if (word[i] != 'г')
            {
                continue;
            }

            word[i] = 'ґ';
            var forms = Dictionary.FindForms(word);
            word[i] = 'г';
            if (forms is not null)
            {
                return forms;
            }

            tries++;
        }

        return null;
    }
}
