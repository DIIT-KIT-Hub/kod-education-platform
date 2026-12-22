using System.Buffers;
using System.Collections.Frozen;
using System.Globalization;

namespace ODC.Platform.Infrastructure.Identity.Passwords;

/// <summary>
/// Recognizes the passwords people choose most (audit AUTH-10; NIST SP 800-63B-4 §3.1.1.2, ASVS 6.2.4) without asking
/// anybody: made of at most <see cref="MostPieces"/> guessable pieces — a word of the embedded list
/// (<c>common-passwords.txt</c>, also with digits for letters or typed in the other keyboard layout), a word about the
/// person or the organizations, a run of the keyboard, of the alphabet or of digits, a repeated character, a year or a date.
/// A piece repeated right after itself counts once, and signs between the pieces count for nothing.
/// </summary>
/// <remarks>
/// A few pieces of a small list are found in no time however long they are together («Password1234», «Київ-2026-admin»),
/// while a phrase is not: every letter outside the list is a piece of its own.
/// </remarks>
internal sealed class CommonPasswords
{
    /// <summary>
    /// The most pieces of a password that is refused.
    /// </summary>
    public const int MostPieces = 3;

    /// <summary>
    /// The shortest word of a piece.
    /// </summary>
    public const int ShortestWord = 3;

    /// <summary>
    /// The shortest run of neighbouring characters.
    /// </summary>
    private const int ShortestRun = 3;

    /// <summary>
    /// The longest piece looked at for a repetition.
    /// </summary>
    private const int LongestRepeated = 16;

    /// <summary>
    /// The name of the embedded list.
    /// </summary>
    private const string ListName = "common-passwords.txt";

    /// <summary>
    /// The keys of the letters of the English layout, in the order of <see cref="UkrainianKeys"/>.
    /// </summary>
    private const string EnglishKeys = "qwertyuiop[]asdfghjkl;'zxcvbnm,.`";

    /// <summary>
    /// The letters of the same keys in the Ukrainian layout.
    /// </summary>
    private const string UkrainianKeys = "йцукенгшщзхїфівапролджєячсмитьбю'";

    /// <summary>
    /// What follows each other on a keyboard, in an alphabet or in counting; read in both directions.
    /// </summary>
    private static readonly string[] Sequences =
    [
        "01234567890",
        "abcdefghijklmnopqrstuvwxyz",
        "абвгґдеєжзиіїйклмнопрстуфхцчшщьюя",
        "абвгдеёжзийклмнопрстуфхцчшщъыьэюя",
        "qwertyuiop",
        "asdfghjkl",
        "zxcvbnm",
        "йцукенгшщзхї",
        "йцукенгшщзхъ",
        "фівапролджє",
        "фывапролджэ",
        "ячсмитьбю",
        "1qaz2wsx3edc4rfv5tgb6yhn7ujm",
        "1q2w3e4r5t6y7u8i9o0p",
        "q1w2e3r4t5y6u7i8o9p0",
        "1йфя2цыч3увс4кам5епи6нрт7гоь",
        "1й2ц3у4к5е6н7г8ш9щ0з",
        "147258369",
        "159753",
    ];

    /// <summary>
    /// What separates the words of the list.
    /// </summary>
    private static readonly SearchValues<char> Breaks = SearchValues.Create(" \t\r\n");

    /// <summary>
    /// The words of the list by their first letter as <see cref="Plain"/> gives it.
    /// </summary>
    private readonly FrozenDictionary<char, string[]> _words;

    /// <summary>
    /// Initializes a new instance of the <see cref="CommonPasswords"/> class: reads the embedded list.
    /// </summary>
    public CommonPasswords()
    {
        var assembly = typeof(CommonPasswords).Assembly;
        using var stream = assembly.GetManifestResourceStream(ListName)
            ?? throw new InvalidOperationException($"{assembly.GetName().Name} has no resource {ListName}.");
        using var reader = new StreamReader(stream);
        var words = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith('#'))
            {
                continue;
            }

            foreach (var range in line.AsSpan().SplitAny(Breaks))
            {
                var word = line[range];
                if (word.Length >= ShortestWord)
                {
                    words.Add(word);
                    words.Add(InOtherLayout(word));
                }
            }
        }

        Count = words.Count;
        _words = words.GroupBy(static w => Plain(w[0])).ToFrozenDictionary(static g => g.Key, static g => g.ToArray());
    }

    /// <summary>
    /// Gets the number of words (each in both keyboard layouts).
    /// </summary>
    public int Count { get; }

    /// <summary>
    /// Whether a password is one of the common ones.
    /// </summary>
    /// <param name="password">The password.</param>
    /// <param name="context">The words about the person and the organizations.</param>
    /// <returns><see langword="true"/> when it is made of a few guessable pieces.</returns>
    public bool Contains(string password, IEnumerable<string> context)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(context);
        var own = context
            .Select(static w => PasswordText.Normalize(w).ToLower(CultureInfo.InvariantCulture))
            .Where(static w => w.Length >= ShortestWord)
            .Distinct(StringComparer.Ordinal)
            .GroupBy(static w => Plain(w[0]))
            .ToDictionary(static g => g.Key, static g => g.ToArray());
        return PiecesOf(PasswordText.Normalize(password).ToLower(CultureInfo.InvariantCulture), own, repetitions: true) <= MostPieces;
    }

    /// <summary>
    /// The letter a character stands for in a password («p@ssw0rd»).
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns>The letter, or the character itself.</returns>
    private static char Plain(char character) => character switch
    {
        '0' => 'o',
        '1' or '!' or '|' or 'l' => 'i',
        '3' => 'e',
        '4' or '@' => 'a',
        '5' or '$' => 's',
        '7' => 't',
        '8' => 'b',
        '9' => 'g',
        _ => character,
    };

    /// <summary>
    /// A word typed on the same keys in the other layout («пароль» — «gfhjkm»).
    /// </summary>
    /// <param name="word">The word.</param>
    /// <returns>The letters of the other layout; a character without one stays.</returns>
    private static string InOtherLayout(string word)
    {
        var (from, to) = char.IsAscii(word[0]) ? (EnglishKeys, UkrainianKeys) : (UkrainianKeys, EnglishKeys);
        return string.Concat(word.Select(c => from.IndexOf(c, StringComparison.Ordinal) is var key and >= 0 ? to[key] : c));
    }

    /// <summary>
    /// Finds the words that stand at a place.
    /// </summary>
    /// <param name="text">The password in lower case.</param>
    /// <param name="start">The place.</param>
    /// <param name="words">The words by their first letter.</param>
    /// <param name="ends">Receives every place a word ends at.</param>
    private static void AddWords(string text, int start, IReadOnlyDictionary<char, string[]> words, HashSet<int> ends)
    {
        if (!words.TryGetValue(Plain(text[start]), out var candidates))
        {
            return;
        }

        foreach (var word in candidates)
        {
            if (word.Length <= text.Length - start && IsWord(text.AsSpan(start, word.Length), word))
            {
                ends.Add(start + word.Length);
            }
        }
    }

    /// <summary>
    /// Whether a part of a password is a word, with digits and signs read as the letters they stand for.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <param name="word">The word.</param>
    /// <returns>The result.</returns>
    private static bool IsWord(ReadOnlySpan<char> part, string word)
    {
        for (var index = 0; index < word.Length; index++)
        {
            if (part[index] != word[index] && Plain(part[index]) != Plain(word[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The length of the run of neighbours, or of one repeated character, that begins at a place.
    /// </summary>
    /// <param name="text">The password in lower case.</param>
    /// <param name="start">The place.</param>
    /// <returns>The length; 1 when nothing runs there.</returns>
    private static int RunAt(string text, int start)
    {
        var longest = 1;
        while (start + longest < text.Length && text[start + longest] == text[start])
        {
            longest++;
        }

        foreach (var sequence in Sequences)
        {
            for (var at = sequence.IndexOf(text[start], StringComparison.Ordinal); at >= 0; at = sequence.IndexOf(text[start], at + 1))
            {
                longest = Math.Max(longest, Math.Max(Follow(text, start, sequence, at, 1), Follow(text, start, sequence, at, -1)));
            }
        }

        return longest;
    }

    /// <summary>
    /// How far a password follows a sequence.
    /// </summary>
    /// <param name="text">The password in lower case.</param>
    /// <param name="start">The place in the password.</param>
    /// <param name="sequence">The sequence.</param>
    /// <param name="at">The place in the sequence.</param>
    /// <param name="direction">1 forward, -1 backward.</param>
    /// <returns>The number of characters.</returns>
    private static int Follow(string text, int start, string sequence, int at, int direction)
    {
        var length = 0;
        while (start + length < text.Length)
        {
            var next = at + (length * direction);
            if (next < 0 || next >= sequence.Length || sequence[next] != text[start + length])
            {
                break;
            }

            length++;
        }

        return length;
    }

    /// <summary>
    /// The length of the year or the date (<c>ddMMyyyy</c>, <c>yyyyMMdd</c>, <c>ddMMyy</c>) at a place.
    /// </summary>
    /// <param name="text">The password.</param>
    /// <param name="start">The place.</param>
    /// <returns>The length; 0 when there is none.</returns>
    private static int DateAt(string text, int start)
    {
        foreach (var format in (ReadOnlySpan<string>)["ddMMyyyy", "yyyyMMdd", "ddMMyy", "yyyy"])
        {
            if (start + format.Length <= text.Length
                && DateOnly.TryParseExact(text.AsSpan(start, format.Length), format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                && date.Year is >= 1900 and < 2100)
            {
                return format.Length;
            }
        }

        return 0;
    }

    /// <summary>
    /// The end of a part repeated right after itself.
    /// </summary>
    /// <param name="text">The password.</param>
    /// <param name="start">Where the part begins.</param>
    /// <param name="length">The length of the part.</param>
    /// <returns>Where its last repetition ends; the end of the part itself when it is not repeated.</returns>
    private static int EndOfRepetition(string text, int start, int length)
    {
        var part = text.AsSpan(start, length);
        var end = start + length;
        while (end + length <= text.Length && text.AsSpan(end, length).SequenceEqual(part))
        {
            end += length;
        }

        return end;
    }

    /// <summary>
    /// Whether a character is only a sign between the pieces.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns>The result.</returns>
    private static bool IsSign(char character) => !char.IsLetterOrDigit(character);

    /// <summary>
    /// The fewest pieces a password is made of.
    /// </summary>
    /// <param name="text">The password in lower case.</param>
    /// <param name="own">The words about the person, by their first letter.</param>
    /// <param name="repetitions">Whether pieces repeated right after themselves are looked for.</param>
    /// <returns>The number of pieces.</returns>
    private int PiecesOf(string text, Dictionary<char, string[]> own, bool repetitions)
    {
        // The fewest pieces of the first characters, for every number of them.
        var fewest = new int[text.Length + 1];
        Array.Fill(fewest, int.MaxValue);
        fewest[0] = 0;
        var ends = new HashSet<int>();
        for (var start = 0; start < text.Length; start++)
        {
            var before = fewest[start];
            if (before > MostPieces)
            {
                continue;
            }

            // Signs are free; another character is a piece, and so are two digits.
            Reach(start + 1, IsSign(text[start]) ? before : before + 1);
            if (start + 1 < text.Length && char.IsAsciiDigit(text[start]) && char.IsAsciiDigit(text[start + 1]))
            {
                Reach(start + 2, before + 1);
            }

            ends.Clear();
            AddWords(text, start, _words, ends);
            AddWords(text, start, own, ends);
            var run = RunAt(text, start);
            for (var length = ShortestRun; length <= run; length++)
            {
                ends.Add(start + length);
            }

            if (DateAt(text, start) is var date and > 0)
            {
                ends.Add(start + date);
            }

            foreach (var end in ends)
            {
                Reach(end, before + 1);
            }

            for (var length = 2; repetitions && length <= LongestRepeated && start + (2 * length) <= text.Length; length++)
            {
                var end = EndOfRepetition(text, start, length);
                if (end > start + length)
                {
                    Reach(end, before + PiecesOf(text.Substring(start, length), own, repetitions: false));
                }
            }
        }

        return fewest[text.Length];

        void Reach(int end, int pieces) => fewest[end] = Math.Min(fewest[end], pieces);
    }
}
