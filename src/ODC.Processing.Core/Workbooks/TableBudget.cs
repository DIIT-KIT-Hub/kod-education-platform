using System.Diagnostics;

namespace ODC.Processing.Core.Workbooks;

/// <summary>
/// What the reading of one table may take: characters, cells and time. The time is asked at every element of the file, an
/// empty cell too, so nothing that costs work goes uncounted.
/// </summary>
internal sealed class TableBudget
{
    /// <summary>
    /// The most characters the cells hold together (a long text many cells share counts for each).
    /// </summary>
    public const int MaxCharacters = 8_000_000;

    /// <summary>
    /// The most cells that hold something: several times what the largest table anybody imports has.
    /// </summary>
    public const int MaxCells = 400_000;

    /// <summary>
    /// The most texts the table the cells share may hold.
    /// </summary>
    public const int MaxSharedTexts = 1_000_000;

    /// <summary>
    /// The longest a table may be read.
    /// </summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(20);

    /// <summary>
    /// The time since the reading began.
    /// </summary>
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>
    /// The characters read.
    /// </summary>
    private long _characters;

    /// <summary>
    /// The cells read.
    /// </summary>
    private int _cells;

    /// <summary>
    /// The characters of the texts the cells share.
    /// </summary>
    private long _sharedCharacters;

    /// <summary>
    /// The texts the cells share.
    /// </summary>
    private int _sharedTexts;

    /// <summary>
    /// Counts a step that holds nothing.
    /// </summary>
    /// <exception cref="TableRefusedException">The reading took too long.</exception>
    public void Tick()
    {
        if (_clock.Elapsed > Deadline)
        {
            throw new TableRefusedException(TableVerdict.TooLarge);
        }
    }

    /// <summary>
    /// Counts a cell that holds something.
    /// </summary>
    /// <param name="characters">Its characters.</param>
    /// <exception cref="TableRefusedException">The table holds too much.</exception>
    public void TakeCell(int characters)
    {
        _cells++;
        TakeText(characters);
        if (_cells > MaxCells)
        {
            throw new TableRefusedException(TableVerdict.TooLarge);
        }
    }

    /// <summary>
    /// Counts the characters a value is shown with.
    /// </summary>
    /// <param name="characters">The characters.</param>
    /// <exception cref="TableRefusedException">The table holds too much.</exception>
    public void TakeText(int characters)
    {
        _characters += characters;
        if (_characters > MaxCharacters)
        {
            throw new TableRefusedException(TableVerdict.TooLarge);
        }

        Tick();
    }

    /// <summary>
    /// Counts a text of the table the cells share.
    /// </summary>
    /// <param name="characters">Its characters.</param>
    /// <exception cref="TableRefusedException">That table holds too much.</exception>
    public void TakeShared(int characters)
    {
        _sharedCharacters += characters;
        _sharedTexts++;
        if (_sharedCharacters > MaxCharacters || _sharedTexts > MaxSharedTexts)
        {
            throw new TableRefusedException(TableVerdict.TooLarge);
        }

        Tick();
    }
}
