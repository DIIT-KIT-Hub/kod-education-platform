using System.Text;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// The text of a file as the rules read it: its first and last lines. What names a document stands in the one or the other,
/// and a text of any size then takes the same time.
/// </summary>
internal sealed class CaptureText
{
    /// <summary>
    /// How many of the first lines are read.
    /// </summary>
    public const int FirstLines = 200;

    /// <summary>
    /// How many of the last lines are read.
    /// </summary>
    public const int LastLines = 100;

    /// <summary>
    /// How many of the first lines may hold the name of the document.
    /// </summary>
    public const int TitleLines = 15;

    /// <summary>
    /// The longest line; a longer one goes on as the next.
    /// </summary>
    public const int LineLength = 1000;

    /// <summary>
    /// The Latin capitals that look like Cyrillic ones.
    /// </summary>
    private const string Latin = "ABCEHIKMOPTXY";

    /// <summary>
    /// The Cyrillic capitals they look like, in the same order.
    /// </summary>
    private const string Cyrillic = "АВСЕНІКМОРТХУ";

    /// <summary>
    /// Initializes a new instance of the <see cref="CaptureText"/> class.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <param name="isRecognized">Whether the text was recognized from a picture.</param>
    private CaptureText(IReadOnlyList<CaptureLine> lines, bool isRecognized)
    {
        Lines = lines;
        IsRecognized = isRecognized;
        Title = Join(lines.Where(static l => l.IsTitle));
        All = Join(lines);
    }

    /// <summary>
    /// Gets the lines.
    /// </summary>
    public IReadOnlyList<CaptureLine> Lines { get; }

    /// <summary>
    /// Gets a value indicating whether the text was recognized from a picture.
    /// </summary>
    public bool IsRecognized { get; }

    /// <summary>
    /// Gets the first lines as one, for phrases a line break may part.
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// Gets all the lines as one.
    /// </summary>
    public string All { get; }

    /// <summary>
    /// Takes the lines of a text.
    /// </summary>
    /// <param name="text">The text with its lines.</param>
    /// <param name="isRecognized">Whether it was recognized from a picture.</param>
    /// <returns>The text for the rules.</returns>
    public static CaptureText Read(string text, bool isRecognized = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        var first = new List<string>(FirstLines);
        var last = new Queue<string>(LastLines + 1);
        foreach (var line in Split(text))
        {
            if (first.Count < FirstLines)
            {
                first.Add(line);
                continue;
            }

            last.Enqueue(line);
            if (last.Count > LastLines)
            {
                _ = last.Dequeue();
            }
        }

        return new CaptureText([.. first.Concat(last).Select(static (line, index) => Line(index, line))], isRecognized);
    }

    /// <summary>
    /// A word or a phrase as the rules read it, with one space between words.
    /// </summary>
    /// <param name="phrase">The phrase.</param>
    /// <returns>The phrase to look for in <see cref="Title"/> and <see cref="All"/>.</returns>
    public static string Normalize(string phrase)
    {
        ArgumentNullException.ThrowIfNull(phrase);
        return string.Join(' ', ToMatch(Clean(phrase)).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Whether a text holds a phrase as whole words.
    /// </summary>
    /// <param name="text">The text, normalized.</param>
    /// <param name="phrase">The phrase, normalized.</param>
    /// <returns>Whether it does.</returns>
    public static bool Holds(string text, string phrase)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(phrase);
        if (phrase.Length == 0)
        {
            return false;
        }

        for (var at = text.IndexOf(phrase, StringComparison.Ordinal); at >= 0; at = text.IndexOf(phrase, at + 1, StringComparison.Ordinal))
        {
            var end = at + phrase.Length;
            var begins = at == 0 || !char.IsLetterOrDigit(phrase[0]) || !char.IsLetterOrDigit(text[at - 1]);
            var ends = end == text.Length || !char.IsLetterOrDigit(phrase[^1]) || !char.IsLetterOrDigit(text[end]);
            if (begins && ends)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The lines of a text that hold something, none longer than <see cref="LineLength"/>.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The lines.</returns>
    private static IEnumerable<string> Split(string text)
    {
        var start = 0;
        while (start < text.Length)
        {
            var end = text.IndexOf('\n', start);
            end = end < 0 ? text.Length : end;
            if (end - start > LineLength)
            {
                // Between two words where there are any, so that no number is cut in half.
                var space = text.LastIndexOf(' ', start + LineLength - 1, LineLength);
                end = space > start ? space : start + LineLength;
            }

            var line = text[start..end].Trim();
            if (line.Length > 0)
            {
                yield return line;
            }

            start = end < text.Length && text[end] is '\n' or ' ' ? end + 1 : end;
        }
    }

    /// <summary>
    /// Makes a line.
    /// </summary>
    /// <param name="index">Its place.</param>
    /// <param name="line">What it holds.</param>
    /// <returns>The line.</returns>
    private static CaptureLine Line(int index, string line)
    {
        var text = Clean(line);
        return new CaptureLine(index, text, ToMatch(text), index < TitleLines);
    }

    /// <summary>
    /// Brings the spaces, the hyphens and the apostrophes to one kind each, character by character.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>A text of the same length.</returns>
    private static string Clean(string text)
        => string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                span[i] = source[i] switch
                {
                    '\u2010' or '\u2011' or '\u2012' or '\u2013' or '\u2014' or '\u2015' or '\u2212' => '-',
                    '\u2019' or '\u2018' or '\u02BC' or '\u0060' or '\u00B4' or '\u2032' => '\'',
                    var other when char.IsWhiteSpace(other) || char.IsControl(other) => ' ',
                    var other => other,
                };
            }
        });

    /// <summary>
    /// The copy of a line the rules read.
    /// </summary>
    /// <param name="text">The line.</param>
    /// <returns>A text of the same length.</returns>
    private static string ToMatch(string text)
    {
        var match = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            _ = match.Append(char.ToUpperInvariant(character));
        }

        var start = 0;
        while (start < match.Length)
        {
            var end = start;
            var isCyrillic = false;
            while (end < match.Length && char.IsLetter(match[end]))
            {
                isCyrillic |= match[end] is >= '\u0400' and <= '\u04FF';
                end++;
            }

            for (var i = start; isCyrillic && i < end; i++)
            {
                var alike = Latin.IndexOf(match[i], StringComparison.Ordinal);
                if (alike >= 0)
                {
                    match[i] = Cyrillic[alike];
                }
            }

            start = end + 1;
        }

        return match.ToString();
    }

    /// <summary>
    /// Joins lines with one space between words.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <returns>The text.</returns>
    private static string Join(IEnumerable<CaptureLine> lines)
        => string.Join(' ', lines.SelectMany(static l => l.Match.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
}
