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
    /// Cuts the pieces: around the first match, and around the first match of another word the first piece does not show.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="terms">The searched words.</param>
    /// <returns>The pieces as one line, or <see langword="null"/> when no word is found.</returns>
    public static string? Cut(string text, SearchTerms terms)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(terms);
        var matches = Find(text, terms.Words);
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
    /// Finds the words of the text that begin with a searched one.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="words">The searched words.</param>
    /// <returns>Where they stand, with the number of the searched word.</returns>
    private static List<(int Start, int End, int Word)> Find(string text, IReadOnlyList<string> words)
    {
        var matches = new List<(int Start, int End, int Word)>();
        var at = 0;
        while (at < text.Length && matches.Count < MaxMatches)
        {
            if (!SearchTerms.IsWordCharacter(text[at]))
            {
                at++;
                continue;
            }

            var start = at;
            while (at < text.Length && SearchTerms.IsWordCharacter(text[at]))
            {
                at++;
            }

            for (var word = 0; word < words.Count; word++)
            {
                if (text.AsSpan(start, at - start).StartsWith(words[word], StringComparison.OrdinalIgnoreCase))
                {
                    matches.Add((start, at, word));
                    break;
                }
            }
        }

        return matches;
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
        var end = Math.Min(text.Length, match.Start + Before + After);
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
