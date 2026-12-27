using System.Globalization;
using System.Text;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Gathers the text of a file up to a number of bytes: every run of white space and control characters becomes one space,
/// and what would confuse the search is left out (soft hyphens, characters without width, private-use ones, which mark the
/// matches of a snippet). The search keeps nothing of how the text lay on the page; whoever looks for a number beside its
/// name asks for the lines: then a line ends with one line feed and a gap between two cells is two spaces.
/// </summary>
/// <param name="maxBytes">The most bytes of UTF-8 kept.</param>
/// <param name="keepsLines">Whether the lines and the gaps between cells are kept.</param>
internal sealed class TextCollector(int maxBytes, bool keepsLines = false)
{
    /// <summary>
    /// The first of the Latin ligatures (<c>ff</c>).
    /// </summary>
    private const int FirstLigature = 0xFB00;

    /// <summary>
    /// What the Latin ligatures stand for, in the order of their code points.
    /// </summary>
    private static readonly string[] Ligatures = ["ff", "fi", "fl", "ffi", "ffl"];

    /// <summary>
    /// The text so far.
    /// </summary>
    private readonly StringBuilder _text = new();

    /// <summary>
    /// The bytes it takes.
    /// </summary>
    private int _bytes;

    /// <summary>
    /// Whether a space stands before the next character.
    /// </summary>
    private bool _space;

    /// <summary>
    /// Whether that space is the gap between two cells.
    /// </summary>
    private bool _cell;

    /// <summary>
    /// Whether that space is the end of a line.
    /// </summary>
    private bool _line;

    /// <summary>
    /// Whether the last character given was a written space: a second one after it makes a gap.
    /// </summary>
    private bool _written;

    /// <summary>
    /// Gets a value indicating whether the lines and the gaps between cells are kept.
    /// </summary>
    public bool KeepsLines => keepsLines;

    /// <summary>
    /// Gets a value indicating whether something did not fit.
    /// </summary>
    public bool IsFull { get; private set; }

    /// <summary>
    /// Gets a value indicating whether nothing was gathered.
    /// </summary>
    public bool IsEmpty => _text.Length == 0;

    /// <summary>
    /// Ends a word.
    /// </summary>
    public void Space() => _space = _text.Length > 0;

    /// <summary>
    /// Ends a cell of a table: a word like any other unless the lines are kept.
    /// </summary>
    public void Cell()
    {
        Space();
        _cell = keepsLines && _space;
    }

    /// <summary>
    /// Ends a line: a word like any other unless the lines are kept.
    /// </summary>
    public void Line()
    {
        Space();
        _line = keepsLines && _space;
    }

    /// <summary>
    /// Adds a part of the text.
    /// </summary>
    /// <param name="part">The part.</param>
    public void Append(ReadOnlySpan<char> part)
    {
        foreach (var rune in part.EnumerateRunes())
        {
            if (IsFull)
            {
                return;
            }

            if (Rune.IsWhiteSpace(rune) || Rune.IsControl(rune))
            {
                Part(rune);
            }
            else if (rune.Value >= FirstLigature && rune.Value < FirstLigature + Ligatures.Length)
            {
                foreach (var letter in Ligatures[rune.Value - FirstLigature])
                {
                    Add(new Rune(letter));
                }
            }
            else if (Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Format or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.Surrogate))
            {
                Add(rune);
            }
        }
    }

    /// <summary>
    /// The gathered text in the composed form of Unicode (<c>и</c> with a breve and <c>й</c> are one letter for the search).
    /// </summary>
    /// <returns>The text.</returns>
    public string Finish() => _text.ToString().Normalize(NormalizationForm.FormC);

    /// <summary>
    /// Whether a character ends a line.
    /// </summary>
    /// <param name="rune">The character.</param>
    /// <returns>Whether it does.</returns>
    private static bool EndsLine(Rune rune) => rune.Value is '\n' or '\r' or '\f' or '\v' or 0x85 or 0x2028 or 0x2029;

    /// <summary>
    /// Takes a white space or a control character.
    /// </summary>
    /// <param name="rune">The character.</param>
    private void Part(Rune rune)
    {
        if (EndsLine(rune))
        {
            Line();
        }
        else if (_written || rune.Value == '\t')
        {
            Cell();
        }
        else
        {
            Space();
        }

        _written = true;
    }

    /// <summary>
    /// Adds a character, after the space that waits, while they fit.
    /// </summary>
    /// <param name="rune">The character.</param>
    private void Add(Rune rune)
    {
        var size = rune.Utf8SequenceLength + GapSize();
        if (IsFull || _bytes + size > maxBytes)
        {
            IsFull = true;
            return;
        }

        if (_space)
        {
            _ = _text.Append(_line ? "\n" : _cell ? "  " : " ");
        }

        _space = false;
        _cell = false;
        _line = false;
        _written = false;
        _ = _text.Append(rune);
        _bytes += size;
    }

    /// <summary>
    /// The bytes of the space that waits.
    /// </summary>
    /// <returns>None, one, or two for the gap between cells.</returns>
    private int GapSize()
    {
        if (!_space)
        {
            return 0;
        }

        return _cell && !_line ? 2 : 1;
    }
}
