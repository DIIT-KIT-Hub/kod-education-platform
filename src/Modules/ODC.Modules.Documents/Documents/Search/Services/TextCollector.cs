using System.Globalization;
using System.Text;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Gathers the text of a file up to a number of bytes: every run of white space and control characters becomes one space,
/// and what would confuse the search is left out (soft hyphens, characters without width, private-use ones, which mark the
/// matches of a snippet).
/// </summary>
/// <param name="maxBytes">The most bytes of UTF-8 kept.</param>
internal sealed class TextCollector(int maxBytes)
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
                Space();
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
    /// Adds a character, after the space that waits, while they fit.
    /// </summary>
    /// <param name="rune">The character.</param>
    private void Add(Rune rune)
    {
        var size = rune.Utf8SequenceLength + (_space ? 1 : 0);
        if (IsFull || _bytes + size > maxBytes)
        {
            IsFull = true;
            return;
        }

        if (_space)
        {
            _ = _text.Append(' ');
            _space = false;
        }

        _ = _text.Append(rune.ToString());
        _bytes += size;
    }
}
