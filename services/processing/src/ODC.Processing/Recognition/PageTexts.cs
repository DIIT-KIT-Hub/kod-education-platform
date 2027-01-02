using System.Text;
using ODC.Processing.Core.Protocol;

namespace ODC.Processing.Recognition;

/// <summary>
/// Gathers the texts of the pages within a number of bytes.
/// </summary>
/// <param name="maxBytes">The most bytes of UTF-8.</param>
internal sealed class PageTexts(int maxBytes)
{
    /// <summary>
    /// What stands between two pages.
    /// </summary>
    private const char Separator = '\f';

    /// <summary>
    /// The text so far.
    /// </summary>
    private readonly StringBuilder _text = new();

    /// <summary>
    /// The bytes it takes.
    /// </summary>
    private int _bytes;

    /// <summary>
    /// Gets how many pages were read.
    /// </summary>
    public int Pages { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the text has no more room.
    /// </summary>
    public bool IsFull { get; private set; }

    /// <summary>
    /// Gets or sets a value indicating whether something of the scan was left out.
    /// </summary>
    public bool IsCut { get; set; }

    /// <summary>
    /// Adds a page, as much of it as there is room for.
    /// </summary>
    /// <param name="page">Its text.</param>
    public void Add(string page)
    {
        if (Pages++ > 0)
        {
            Add(new Rune(Separator));
        }

        foreach (var rune in page.Trim().EnumerateRunes())
        {
            // The only form feeds are those between the pages, and no other control character says anything.
            Add(Rune.IsControl(rune) && rune.Value != '\n' ? new Rune(' ') : rune);
            if (IsFull)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Gives what was gathered.
    /// </summary>
    /// <param name="nextPage">The page another request goes on with, or 0 when the scan has none left.</param>
    /// <returns>The words of the scan; text that is full goes on nowhere.</returns>
    public RecognizedText Finish(int nextPage) => new(_text.ToString().TrimEnd(), Pages, IsCut || IsFull, IsFull ? 0 : nextPage);

    /// <summary>
    /// Adds a character while there is room.
    /// </summary>
    /// <param name="rune">The character.</param>
    private void Add(Rune rune)
    {
        if (IsFull || _bytes + rune.Utf8SequenceLength > maxBytes)
        {
            IsFull = true;
            return;
        }

        _ = _text.Append(rune);
        _bytes += rune.Utf8SequenceLength;
    }
}
