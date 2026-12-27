using System.Globalization;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// Reads an amount of hryvnias written in Ukrainian words: "двадцять одна тисяча сто грн 50 коп.". Whoever wrote the digits
/// wrote it a second time, so the two confirm each other.
/// </summary>
internal static class AmountInWords
{
    /// <summary>
    /// The place a number under a thousand begins at.
    /// </summary>
    private const int Thousand = 1000;

    /// <summary>
    /// The words of the numbers under a thousand.
    /// </summary>
    private static readonly Dictionary<string, int> Numbers = new(StringComparer.Ordinal)
    {
        ["ОДИН"] = 1, ["ОДНА"] = 1, ["ОДНУ"] = 1, ["ОДНЕ"] = 1, ["ДВА"] = 2, ["ДВІ"] = 2, ["ТРИ"] = 3, ["ЧОТИРИ"] = 4,
        ["П'ЯТЬ"] = 5, ["ШІСТЬ"] = 6, ["СІМ"] = 7, ["ВІСІМ"] = 8, ["ДЕВ'ЯТЬ"] = 9, ["ДЕСЯТЬ"] = 10, ["ОДИНАДЦЯТЬ"] = 11,
        ["ДВАНАДЦЯТЬ"] = 12, ["ТРИНАДЦЯТЬ"] = 13, ["ЧОТИРНАДЦЯТЬ"] = 14, ["П'ЯТНАДЦЯТЬ"] = 15, ["ШІСТНАДЦЯТЬ"] = 16,
        ["СІМНАДЦЯТЬ"] = 17, ["ВІСІМНАДЦЯТЬ"] = 18, ["ДЕВ'ЯТНАДЦЯТЬ"] = 19, ["ДВАДЦЯТЬ"] = 20, ["ТРИДЦЯТЬ"] = 30, ["СОРОК"] = 40,
        ["П'ЯТДЕСЯТ"] = 50, ["ШІСТДЕСЯТ"] = 60, ["СІМДЕСЯТ"] = 70, ["ВІСІМДЕСЯТ"] = 80, ["ДЕВ'ЯНОСТО"] = 90, ["СТО"] = 100,
        ["ДВІСТІ"] = 200, ["ТРИСТА"] = 300, ["ЧОТИРИСТА"] = 400, ["П'ЯТСОТ"] = 500, ["ШІСТСОТ"] = 600, ["СІМСОТ"] = 700,
        ["ВІСІМСОТ"] = 800, ["ДЕВ'ЯТСОТ"] = 900,
    };

    /// <summary>
    /// The words of the thousands, the millions and the billions.
    /// </summary>
    private static readonly Dictionary<string, long> Scales = new(StringComparer.Ordinal)
    {
        ["ТИСЯЧА"] = 1_000, ["ТИСЯЧУ"] = 1_000, ["ТИСЯЧІ"] = 1_000, ["ТИСЯЧ"] = 1_000,
        ["МІЛЬЙОН"] = 1_000_000, ["МІЛЬЙОНИ"] = 1_000_000, ["МІЛЬЙОНІВ"] = 1_000_000,
        ["МІЛЬЯРД"] = 1_000_000_000, ["МІЛЬЯРДИ"] = 1_000_000_000, ["МІЛЬЯРДІВ"] = 1_000_000_000,
    };

    /// <summary>
    /// Finds the amounts written in words; one may go on over the end of a line.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The amounts with the lines they end on.</returns>
    public static IReadOnlyList<(decimal Amount, CaptureLine Line)> Find(CaptureText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var words = text.Lines.SelectMany(static l => Words(l.Match).Select(w => (Word: w, Line: l))).ToList();
        var found = new List<(decimal Amount, CaptureLine Line)>();
        var start = -1;
        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i].Word;
            if (IsHryvnia(word))
            {
                if (start >= 0 && Read(words, start, i) is { } whole)
                {
                    found.Add((whole + (Kopecks(words, i + 1) / 100m), words[i].Line));
                }

                start = -1;
            }
            else if (!Numbers.ContainsKey(word) && !Scales.ContainsKey(word) && word != "НУЛЬ")
            {
                start = -1;
            }
            else if (start < 0)
            {
                start = i;
            }
        }

        return found;
    }

    /// <summary>
    /// The words and the numbers of a line.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The words in their order.</returns>
    private static IEnumerable<string> Words(string line)
    {
        var start = -1;
        for (var i = 0; i <= line.Length; i++)
        {
            var isPart = i < line.Length && (char.IsLetterOrDigit(line[i]) || (line[i] == '\'' && start >= 0));
            if (isPart && start < 0)
            {
                start = i;
            }
            else if (!isPart && start >= 0)
            {
                yield return line[start..i].TrimEnd('\'');
                start = -1;
            }
        }
    }

    /// <summary>
    /// Whether a word names the hryvnia.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsHryvnia(string word) => word == "ГРН" || word.StartsWith("ГРИВ", StringComparison.Ordinal);

    /// <summary>
    /// Reads a whole number.
    /// </summary>
    /// <param name="words">The words.</param>
    /// <param name="start">The first word of the number.</param>
    /// <param name="end">The word after the last one.</param>
    /// <returns>The number, or <see langword="null"/> when the words make none.</returns>
    private static long? Read(List<(string Word, CaptureLine Line)> words, int start, int end)
    {
        if (end - start == 1 && words[start].Word == "НУЛЬ")
        {
            return 0;
        }

        long total = 0;
        var part = 0;
        var under = Thousand;
        var scale = long.MaxValue;
        for (var i = start; i < end; i++)
        {
            if (Scales.TryGetValue(words[i].Word, out var next))
            {
                if (next >= scale)
                {
                    return null;
                }

                total += Math.Max(part, 1) * next;
                (part, under, scale) = (0, Thousand, next);
            }
            else if (Numbers.TryGetValue(words[i].Word, out var number) && Place(number) < under)
            {
                part += number;
                under = number is >= 10 and < 20 ? 1 : Place(number);
            }
            else
            {
                return null;
            }
        }

        return total + part;
    }

    /// <summary>
    /// The place of a number: what may follow it has a smaller one.
    /// </summary>
    /// <param name="number">A number of the dictionary.</param>
    /// <returns>100, 10 or 1.</returns>
    private static int Place(int number) => number switch
    {
        >= 100 => 100,
        >= 10 => 10,
        _ => 1,
    };

    /// <summary>
    /// The kopecks after the hryvnias, in digits or in words.
    /// </summary>
    /// <param name="words">The words.</param>
    /// <param name="start">The word after the hryvnias.</param>
    /// <returns>The kopecks; none when they are not written.</returns>
    private static long Kopecks(List<(string Word, CaptureLine Line)> words, int start)
    {
        var end = start;
        while (end < words.Count && end - start < 3 && !words[end].Word.StartsWith("КОП", StringComparison.Ordinal))
        {
            end++;
        }

        if (end == start || end >= words.Count || !words[end].Word.StartsWith("КОП", StringComparison.Ordinal))
        {
            return 0;
        }

        var kopecks = end - start == 1 && int.TryParse(words[start].Word, NumberStyles.None, CultureInfo.InvariantCulture, out var digits)
            ? digits
            : Read(words, start, end);
        return kopecks is >= 0 and < 100 ? kopecks.Value : 0;
    }
}
