using System.Collections.Frozen;
using System.IO.Compression;
using System.Text;

namespace ODC.Platform.Infrastructure.Morphology;

/// <summary>
/// The Hunspell dictionary of Ukrainian in memory (the README beside this file tells where it comes from), immutable once
/// read: its words, the rules that make their forms, and the supplement of what the rules do not link. A form is taken back
/// to its stems by the endings the rules put on, and every stem gives all of its forms.
/// </summary>
/// <remarks>
/// The words lie one after another in a single array, sorted, and are found by halves: some 10 MB for 320 000 words, where a
/// string and an entry of a hash table for each would take several times as much. Finding the forms of a word takes some
/// tens of microseconds. Only what Hunspell offers and this dictionary uses is read: suffixes with flags of one character.
/// </remarks>
internal sealed class HunspellDictionary
{
    /// <summary>
    /// The most forms of an answer. The richest word of the dictionary has 78; the limit is for a dictionary to come.
    /// </summary>
    public const int MaxForms = 256;

    /// <summary>
    /// The longest word looked for; the longest one of the dictionary has 34 letters.
    /// </summary>
    private const int MaxWordLength = 64;

    /// <summary>
    /// The file of the rules in the archive.
    /// </summary>
    private const string RulesName = "uk_UA.aff";

    /// <summary>
    /// The file of the words in the archive.
    /// </summary>
    private const string WordsName = "uk_UA.dic";

    /// <summary>
    /// The letters of the words, one after another.
    /// </summary>
    private readonly char[] _letters;

    /// <summary>
    /// Where each word begins in <see cref="_letters"/>, and at the end where the last one ends.
    /// </summary>
    private readonly int[] _starts;

    /// <summary>
    /// The number of each word's flags in <see cref="_flagSets"/>.
    /// </summary>
    private readonly ushort[] _flagsOfWords;

    /// <summary>
    /// The flags words have, each set once.
    /// </summary>
    private readonly string[] _flagSets;

    /// <summary>
    /// The rules by their flag.
    /// </summary>
    private readonly FrozenDictionary<char, AffixRule[]> _rulesByFlag;

    /// <summary>
    /// The rules by the ending they put on.
    /// </summary>
    private readonly FrozenDictionary<string, AffixRule[]> _rulesByEnding;

    /// <summary>
    /// The groups of the supplement by each of the words that stand for them.
    /// </summary>
    private readonly FrozenDictionary<string, string[]> _groups;

    /// <summary>
    /// The parts of words the supplement says are written in two ways («проєкт» and «проект»).
    /// </summary>
    private readonly (string One, string Other)[] _spellings;

    /// <summary>
    /// The length of the longest ending a rule puts on.
    /// </summary>
    private readonly int _longestEnding;

    /// <summary>
    /// Initializes a new instance of the <see cref="HunspellDictionary"/> class: packs the sorted words.
    /// </summary>
    /// <param name="entries">The words with their flags, sorted by the word; one may stand several times.</param>
    /// <param name="rules">The rules.</param>
    /// <param name="groups">The groups of the supplement by each of the words that stand for them.</param>
    /// <param name="spellings">The parts of words written in two ways.</param>
    private HunspellDictionary(List<(string Word, string Flags)> entries, List<AffixRule> rules, FrozenDictionary<string, string[]> groups, (string One, string Other)[] spellings)
    {
        var letters = new List<char>();
        var starts = new List<int>();
        var flagsOfWords = new List<ushort>();
        var flagSets = new List<string>();
        var numbers = new Dictionary<string, ushort>(StringComparer.Ordinal);
        var at = 0;
        while (at < entries.Count)
        {
            // «Віра» and «віра» are one word here, with the flags of both.
            var (word, flags) = entries[at];
            at++;
            while (at < entries.Count && entries[at].Word == word)
            {
                flags = string.Concat(flags.Union(entries[at].Flags));
                at++;
            }

            if (!numbers.TryGetValue(flags, out var number))
            {
                number = checked((ushort)flagSets.Count);
                numbers.Add(flags, number);
                flagSets.Add(flags);
            }

            starts.Add(letters.Count);
            letters.AddRange(word);
            flagsOfWords.Add(number);
        }

        starts.Add(letters.Count);
        _letters = [.. letters];
        _starts = [.. starts];
        _flagsOfWords = [.. flagsOfWords];
        _flagSets = [.. flagSets];
        _rulesByFlag = rules.GroupBy(static r => r.Flag).ToFrozenDictionary(static g => g.Key, static g => g.ToArray());
        _rulesByEnding = rules.GroupBy(static r => r.Add, StringComparer.Ordinal).ToFrozenDictionary(static g => g.Key, static g => g.ToArray(), StringComparer.Ordinal);
        _groups = groups;
        _spellings = spellings;
        _longestEnding = rules.Count == 0 ? 0 : rules.Max(static r => r.Add.Length);
        RuleCount = rules.Count;
    }

    /// <summary>
    /// Gets the number of different words.
    /// </summary>
    public int WordCount => _flagsOfWords.Length;

    /// <summary>
    /// Gets the number of rules.
    /// </summary>
    public int RuleCount { get; }

    /// <summary>
    /// Reads the dictionary. A line that is not understood is passed over; the words lie in some 40 MB of strings until they
    /// are packed, which are free again once it returns.
    /// </summary>
    /// <param name="archive">The archive of the dictionary, as its authors publish it.</param>
    /// <param name="supplement">The groups of words the rules do not link.</param>
    /// <returns>The dictionary.</returns>
    public static HunspellDictionary Load(Stream archive, Stream supplement)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(supplement);
        using var zip = new ZipArchive(archive, ZipArchiveMode.Read, leaveOpen: true);
        var entries = ReadWords(zip);
        entries.Sort(static (one, other) => string.CompareOrdinal(one.Word, other.Word));
        var (groups, spellings) = ReadSupplement(supplement);
        return new HunspellDictionary(entries, ReadRules(zip), groups, spellings);
    }

    /// <summary>
    /// Whether the words of the dictionary are written with a character: a lower-case letter of the Ukrainian alphabet or the
    /// apostrophe.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns>Whether they are.</returns>
    public static bool IsLetter(char character) => character is (>= 'а' and <= 'щ') or 'ь' or 'ю' or 'я' or 'є' or 'і' or 'ї' or 'ґ' or '\'';

    /// <summary>
    /// Finds every form of every word the given one is a form of. A word with a part that is written in two ways is looked
    /// for in both, and its forms are given in both: documents of before 2019 write «проекту» where the dictionary has «проєкт».
    /// </summary>
    /// <param name="word">The word, in lower case and in the spelling of the dictionary.</param>
    /// <returns>The forms, the given one first, each once; or <see langword="null"/> when the word is not known.</returns>
    public List<string>? FindForms(ReadOnlySpan<char> word)
    {
        var forms = new List<string>();
        var known = new HashSet<string>(StringComparer.Ordinal);
        Add(word.ToString(), forms, known);
        var isKnown = AddFormsOf(word, forms, known);
        if (OtherSpellingOf(word) is { } respelled)
        {
            isKnown |= AddFormsOf(respelled, forms, known);

            // Every form found is given in the other spelling too; the list grows, so its length of now is kept.
            var found = isKnown ? forms.Count : 0;
            for (var i = 0; i < found; i++)
            {
                if (OtherSpellingOf(forms[i]) is { } twin)
                {
                    Add(twin, forms, known);
                }
            }
        }

        return isKnown ? forms : null;
    }

    /// <summary>
    /// Adds a form unless it is there or the answer is full.
    /// </summary>
    /// <param name="form">The form.</param>
    /// <param name="forms">The answer.</param>
    /// <param name="known">The forms in the answer.</param>
    private static void Add(string form, List<string> forms, HashSet<string> known)
    {
        if (forms.Count < MaxForms && known.Add(form))
        {
            forms.Add(form);
        }
    }

    /// <summary>
    /// Opens a file of the archive.
    /// </summary>
    /// <param name="zip">The archive.</param>
    /// <param name="name">The name of the file.</param>
    /// <returns>The reader of its lines.</returns>
    private static StreamReader Open(ZipArchive zip, string name)
        => new((zip.GetEntry(name) ?? throw new InvalidOperationException($"The archive of the dictionary has no file {name}.")).Open(), Encoding.UTF8);

    /// <summary>
    /// Reads the words with their flags: lines like <c>договір/ab</c> after the one with their number. What holds a hyphen, a
    /// digit or a dot is left out, since the search cuts words there, and so are the lines of settings, which begin with a plus.
    /// </summary>
    /// <param name="zip">The archive.</param>
    /// <returns>The words in lower case, in the order of the file.</returns>
    private static List<(string Word, string Flags)> ReadWords(ZipArchive zip)
    {
        var entries = new List<(string Word, string Flags)>();
        var flagSets = new Dictionary<string, string>(StringComparer.Ordinal);
        using var reader = Open(zip, WordsName);
        while (reader.ReadLine() is { } line)
        {
            var slash = line.IndexOf('/', StringComparison.Ordinal);
            var word = (slash < 0 ? line : line[..slash]).ToLowerInvariant();
            if (word.Length is 0 or > MaxWordLength || !word.All(IsLetter))
            {
                continue;
            }

            // A few hundred sets of flags serve every word.
            var flags = slash < 0 ? string.Empty : line[(slash + 1)..];
            if (!flagSets.TryGetValue(flags, out var kept))
            {
                flagSets.Add(flags, flags);
                kept = flags;
            }

            entries.Add((word, kept));
        }

        return entries;
    }

    /// <summary>
    /// Reads the rules: lines like <c>SFX a ір ору ір</c> (the flag, the ending taken off, the one put on, the condition; a
    /// zero for none). The line that opens the rules of a flag has one part less.
    /// </summary>
    /// <param name="zip">The archive.</param>
    /// <returns>The rules.</returns>
    private static List<AffixRule> ReadRules(ZipArchive zip)
    {
        var rules = new List<AffixRule>();
        using var reader = Open(zip, RulesName);
        while (reader.ReadLine() is { } line)
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 5 && parts[0] == "SFX" && parts[1].Length == 1 && AffixCondition.Parse(parts[4]) is { } condition)
            {
                rules.Add(new AffixRule(parts[1][0], EndingOf(parts[2]), EndingOf(parts[3]), condition));
            }
        }

        return rules;
    }

    /// <summary>
    /// Reads an ending of a rule.
    /// </summary>
    /// <param name="part">The ending as the dictionary writes it.</param>
    /// <returns>The ending, empty for a zero.</returns>
    private static string EndingOf(string part) => part == "0" ? string.Empty : part;

    /// <summary>
    /// Reads the supplement: a group of forms in every line, one that begins with <c>#</c> being a comment. The forms after
    /// a bar belong to the group without standing for it: they are found with the others, but asked about themselves they
    /// are what the dictionary says («друга» is far more often «другий» than «друг»). A line that begins with a tilde names
    /// the two ways a part of words is written.
    /// </summary>
    /// <param name="supplement">The supplement.</param>
    /// <returns>The groups by each of the words that stand for them, and the parts of words written in two ways.</returns>
    private static (FrozenDictionary<string, string[]> Groups, (string One, string Other)[] Spellings) ReadSupplement(Stream supplement)
    {
        var groups = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var spellings = new List<(string One, string Other)>();
        using var reader = new StreamReader(supplement, Encoding.UTF8, leaveOpen: true);
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith('~'))
            {
                if (line[1..].Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var one, var other] && one != other)
                {
                    spellings.Add((one, other));
                }

                continue;
            }

            var bar = line.IndexOf('|', StringComparison.Ordinal);
            var standing = (bar < 0 ? line : line[..bar]).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string[] group = [.. standing, .. (bar < 0 ? string.Empty : line[(bar + 1)..]).Split(' ', StringSplitOptions.RemoveEmptyEntries)];
            foreach (var word in standing)
            {
                groups[word] = group;
            }
        }

        return (groups.ToFrozenDictionary(StringComparer.Ordinal), [.. spellings]);
    }

    /// <summary>
    /// Adds the forms of a word: its group of the supplement, else those of every word of the dictionary it is a form of. A
    /// word of the supplement is answered by its group alone, which lists the forms whole: the rules would add those of
    /// another word written the same («діти» is also a verb, whose forms «діло» and «діла» have nothing to do with children).
    /// </summary>
    /// <param name="word">The word.</param>
    /// <param name="forms">The answer.</param>
    /// <param name="known">The forms in the answer.</param>
    /// <returns>Whether the word is known.</returns>
    private bool AddFormsOf(ReadOnlySpan<char> word, List<string> forms, HashSet<string> known)
    {
        if (_groups.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(word, out var group))
        {
            foreach (var member in group)
            {
                Add(member, forms, known);
            }

            return true;
        }

        var stems = FindStems(word);
        foreach (var stem in stems)
        {
            AddForms(stem, forms, known);
        }

        return stems.Count > 0;
    }

    /// <summary>
    /// Writes a word the other way, when it holds a part that is written in two.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <returns>The word in the other spelling, or <see langword="null"/> when it has one only.</returns>
    private string? OtherSpellingOf(ReadOnlySpan<char> word)
    {
        foreach (var (one, other) in _spellings)
        {
            if (word.Contains(one, StringComparison.Ordinal))
            {
                return word.ToString().Replace(one, other, StringComparison.Ordinal);
            }

            if (word.Contains(other, StringComparison.Ordinal))
            {
                return word.ToString().Replace(other, one, StringComparison.Ordinal);
            }
        }

        return null;
    }

    /// <summary>
    /// Finds the words of the dictionary the given one is a form of: itself, and every stem that gives it by a rule.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <returns>The numbers of the words, each once.</returns>
    private List<int> FindStems(ReadOnlySpan<char> word)
    {
        var stems = new List<int>();
        if (word.Length > MaxWordLength)
        {
            return stems;
        }

        if (IndexOf(word) is >= 0 and var itself)
        {
            stems.Add(itself);
        }

        var rulesByEnding = _rulesByEnding.GetAlternateLookup<ReadOnlySpan<char>>();
        Span<char> stem = stackalloc char[MaxWordLength];
        word.CopyTo(stem);
        for (var length = 0; length <= Math.Min(_longestEnding, word.Length); length++)
        {
            if (!rulesByEnding.TryGetValue(word[^length..], out var rules))
            {
                continue;
            }

            // The rules of an ending write over what stands after the part of the word they all keep.
            var kept = word.Length - length;
            foreach (var rule in rules)
            {
                if (kept + rule.Strip.Length > MaxWordLength)
                {
                    continue;
                }

                rule.Strip.CopyTo(stem[kept..]);
                var candidate = stem[..(kept + rule.Strip.Length)];
                if (rule.Fits(candidate)
                    && IndexOf(candidate) is >= 0 and var index
                    && _flagSets[_flagsOfWords[index]].Contains(rule.Flag, StringComparison.Ordinal)
                    && !stems.Contains(index))
                {
                    stems.Add(index);
                }
            }
        }

        return stems;
    }

    /// <summary>
    /// Adds every form of a word of the dictionary.
    /// </summary>
    /// <param name="index">The number of the word.</param>
    /// <param name="forms">The answer.</param>
    /// <param name="known">The forms in the answer.</param>
    private void AddForms(int index, List<string> forms, HashSet<string> known)
    {
        var stem = WordAt(index);
        Add(stem.ToString(), forms, known);
        foreach (var flag in _flagSets[_flagsOfWords[index]])
        {
            if (!_rulesByFlag.TryGetValue(flag, out var rules))
            {
                continue;
            }

            foreach (var rule in rules)
            {
                if (rule.Fits(stem))
                {
                    Add(rule.Apply(stem), forms, known);
                }
            }
        }
    }

    /// <summary>
    /// Finds a word of the dictionary.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <returns>Its number, or a negative one when the dictionary does not have it.</returns>
    private int IndexOf(ReadOnlySpan<char> word)
    {
        var low = 0;
        var high = WordCount - 1;
        while (low <= high)
        {
            var middle = low + ((high - low) / 2);
            var order = WordAt(middle).SequenceCompareTo(word);
            if (order == 0)
            {
                return middle;
            }

            if (order < 0)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return -1;
    }

    /// <summary>
    /// The letters of a word of the dictionary.
    /// </summary>
    /// <param name="index">The number of the word.</param>
    /// <returns>The word.</returns>
    private ReadOnlySpan<char> WordAt(int index) => _letters.AsSpan(_starts[index].._starts[index + 1]);
}
