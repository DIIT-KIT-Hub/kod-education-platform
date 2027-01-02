using System.Text;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Cuts out of a text the pieces that show where the searched words stand. The answer is plain text: each match stands
/// between two private-use characters, which <see cref="TextCollector"/> never lets into a text, and the client draws them.
/// </summary>
internal static class SnippetText
{
    /// <summary>
    /// The character before a match.
    /// </summary>
    public const char MatchStart = '\uE000';

    /// <summary>
    /// The character after a match.
    /// </summary>
    public const char MatchEnd = '\uE001';

    /// <summary>
    /// The most characters shown before the first match of a piece.
    /// </summary>
    private const int Before = 50;

    /// <summary>
    /// The most characters shown after the first match of a piece.
    /// </summary>
    private const int After = 110;

    /// <summary>
    /// The most matches looked at.
    /// </summary>
    private const int MaxMatches = 1000;

    /// <summary>
    /// Cuts the pieces: around the first match, and around the first match of another term the first piece does not show.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="terms">What is searched.</param>
    /// <returns>The pieces as one line, or <see langword="null"/> when nothing of it is found.</returns>
    public static string? Cut(string text, SearchTerms terms)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(terms);
        var matches = Find(text, terms.Terms);
        if (matches.Count == 0)
        {
            return null;
        }

        var (start, end) = Around(text, matches[0], 0);
        var line = new StringBuilder();
        Write(line, text, start, end, matches);

        var shown = matches.Where(m => m.Start >= start && m.End <= end).Select(static m => m.Word).ToHashSet();
        var other = matches.FindIndex(m => m.Start >= end && !shown.Contains(m.Word));
        if (other >= 0)
        {
            var (from, to) = Around(text, matches[other], end);
            _ = line.Append(' ');
            Write(line, text, from, to, matches);
        }

        return line.ToString();
    }

    /// <summary>
    /// Finds the words of the text that were searched, in one pass over it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="terms">What is searched.</param>
    /// <returns>Where they stand, with the number of the term.</returns>
    private static List<(int Start, int End, int Word)> Find(string text, IReadOnlyList<SearchTerm> terms)
    {
        var (words, runs, beginnings) = Arrange(terms);
        var wordsBySpan = words.GetAlternateLookup<ReadOnlySpan<char>>();
        var runsBySpan = runs.GetAlternateLookup<ReadOnlySpan<char>>();
        var matches = new List<(int Start, int End, int Word)>();
        Span<char> buffer = stackalloc char[SearchTerms.MaxWordLength];
        var at = 0;
        while (matches.Count < MaxMatches && NextWord(text, at) is { } place)
        {
            at = place.End;
            var word = Fold(text, place, buffer);

            // A run of words first: «п'ять» is marked whole, though its «п» may be a term of its own.
            if (runsBySpan.TryGetValue(word, out var candidates) && FindRun(text, place, candidates) is { Count: > 0 } run)
            {
                matches.AddRange(run);
                at = run[^1].End;
            }
            else if (place.End - place.Start <= SearchTerms.MaxWordLength && wordsBySpan.TryGetValue(word, out var term))
            {
                matches.Add((place.Start, place.End, term));
            }
            else
            {
                foreach (var (beginning, number) in beginnings)
                {
                    if (word.StartsWith(beginning, StringComparison.Ordinal))
                    {
                        matches.Add((place.Start, place.End, number));
                        break;
                    }
                }
            }
        }

        return matches;
    }

    /// <summary>
    /// Arranges what is searched so that a word of the text is compared once, however many forms there are.
    /// </summary>
    /// <param name="terms">What is searched.</param>
    /// <returns>The single words with their terms, the runs of words by their first one, and the beginnings of words.</returns>
    private static (Dictionary<string, int> Words, Dictionary<string, List<(IReadOnlyList<string> Words, int Term)>> Runs, List<(string Beginning, int Term)> Beginnings) Arrange(IReadOnlyList<SearchTerm> terms)
    {
        var words = new Dictionary<string, int>(StringComparer.Ordinal);
        var runs = new Dictionary<string, List<(IReadOnlyList<string> Words, int Term)>>(StringComparer.Ordinal);
        var beginnings = new List<(string Beginning, int Term)>();
        for (var term = 0; term < terms.Count; term++)
        {
            foreach (var alternative in terms[term].Alternatives)
            {
                if (terms[term].IsPrefix)
                {
                    beginnings.Add((alternative[0], term));
                }
                else if (alternative.Count == 1)
                {
                    _ = words.TryAdd(alternative[0], term);
                }
                else
                {
                    if (!runs.TryGetValue(alternative[0], out var sameStart))
                    {
                        sameStart = [];
                        runs.Add(alternative[0], sameStart);
                    }

                    sameStart.Add((alternative, term));
                }
            }
        }

        return (words, runs, beginnings);
    }

    /// <summary>
    /// Finds the longest searched run of words that begins at a word of the text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="first">The word.</param>
    /// <param name="candidates">The runs that begin with it.</param>
    /// <returns>The words of the run, none when no run stands there.</returns>
    private static List<(int Start, int End, int Word)> FindRun(string text, (int Start, int End) first, List<(IReadOnlyList<string> Words, int Term)> candidates)
    {
        var longest = new List<(int Start, int End, int Word)>();
        Span<char> buffer = stackalloc char[SearchTerms.MaxWordLength];
        foreach (var (words, term) in candidates)
        {
            var run = new List<(int Start, int End, int Word)> { (first.Start, first.End, term) };
            while (run.Count < words.Count && NextWord(text, run[^1].End) is { } next && Fold(text, next, buffer).SequenceEqual(words[run.Count].AsSpan()))
            {
                run.Add((next.Start, next.End, term));
            }

            if (run.Count == words.Count && run.Count > longest.Count)
            {
                longest = run;
            }
        }

        return longest;
    }

    /// <summary>
    /// Finds the next word of the text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="from">Where to look from.</param>
    /// <returns>Where the word stands, or <see langword="null"/> when there is none.</returns>
    private static (int Start, int End)? NextWord(string text, int from)
    {
        var start = from;
        while (start < text.Length && !SearchTerms.IsWordCharacter(text[start]))
        {
            start++;
        }

        var end = start;
        while (end < text.Length && SearchTerms.IsWordCharacter(text[end]))
        {
            end++;
        }

        return end == start ? null : (start, end);
    }

    /// <summary>
    /// Folds a word of the text like the searched ones.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="place">Where the word stands.</param>
    /// <param name="buffer">Where to write; what does not fit is left out, as of a searched word.</param>
    /// <returns>The folded word.</returns>
    private static ReadOnlySpan<char> Fold(string text, (int Start, int End) place, Span<char> buffer)
    {
        var length = Math.Min(place.End - place.Start, buffer.Length);
        for (var i = 0; i < length; i++)
        {
            buffer[i] = SearchFolding.Fold(text[place.Start + i]);
        }

        return buffer[..length];
    }

    /// <summary>
    /// The bounds of the piece around a match: whole words, unless one is longer than the piece.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="match">The match.</param>
    /// <param name="earliest">Where the piece may begin at the earliest.</param>
    /// <returns>The bounds.</returns>
    private static (int Start, int End) Around(string text, (int Start, int End, int Word) match, int earliest)
    {
        var start = Math.Max(earliest, match.Start - Before);
        if (start > 0 && text[start - 1] != ' ')
        {
            var blank = text.IndexOf(' ', start, match.Start - start);
            start = blank < 0 ? match.Start : blank + 1;
        }

        // A word without an end (a file with no spaces) is cut too.
        var end = Math.Min(text.Length, match.Start + After);
        if (end < text.Length && text[end] != ' ' && match.End < end)
        {
            var blank = text.LastIndexOf(' ', end - 1, end - match.End);
            end = blank < 0 ? match.End : blank;
        }

        return (start, end);
    }

    /// <summary>
    /// Writes a piece with its matches marked; an ellipsis tells that the text goes on.
    /// </summary>
    /// <param name="line">Where to write.</param>
    /// <param name="text">The text.</param>
    /// <param name="start">Where the piece begins.</param>
    /// <param name="end">Where it ends.</param>
    /// <param name="matches">The matches of the text.</param>
    private static void Write(StringBuilder line, string text, int start, int end, List<(int Start, int End, int Word)> matches)
    {
        if (start > 0)
        {
            _ = line.Append('…');
        }

        var at = start;
        foreach (var match in matches.Where(m => m.Start >= start && m.Start < end))
        {
            var until = Math.Min(match.End, end);
            _ = line.Append(text, at, match.Start - at).Append(MatchStart).Append(text, match.Start, until - match.Start).Append(MatchEnd);
            at = until;
        }

        _ = line.Append(text, at, end - at);
        if (end < text.Length)
        {
            _ = line.Append('…');
        }
    }
}
