namespace ODC.Processing.Core.Workbooks;

/// <summary>
/// What became of an uploaded table.
/// </summary>
public enum TableVerdict
{
    /// <summary>
    /// It was read; it may have no rows.
    /// </summary>
    Read,

    /// <summary>
    /// It is no table of its kind, or a damaged one.
    /// </summary>
    Unreadable,

    /// <summary>
    /// It holds or unpacks into too much, or took too long.
    /// </summary>
    TooLarge,

    /// <summary>
    /// A cell lies beyond the allowed rows and columns.
    /// </summary>
    TooWide,

    /// <summary>
    /// It has more lines than allowed.
    /// </summary>
    TooManyRows,

    /// <summary>
    /// A cell holds a formula (<see cref="TableOutcome.Cell"/>).
    /// </summary>
    Formula,

    /// <summary>
    /// The sheet that would be read is hidden and holds data.
    /// </summary>
    HiddenSheet,

    /// <summary>
    /// A hidden row or column holds data, so the person would import what they do not see.
    /// </summary>
    HiddenCells,
}
